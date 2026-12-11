using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlAcceptanceAuditTests
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests";
    private const string BranchTwo = "/api/companies/1/branches/2/service-requests";

    [PostgreSqlFact]
    public async Task AuditIdentifiesTheAcceptanceAndIsOnlyReadableWithinItsBranch()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var address = Assert.Single(server.Urls);
        var firstLogin = logins.Single(login => login.BranchId == 1);
        using var first = Client(address, firstLogin);
        using var second = Client(address, logins.Single(login => login.BranchId == 2));
        using var accepted = await AcceptAsync(first);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var location = Assert.IsType<Uri>(accepted.Headers.Location).OriginalString;
        var trackingNumber = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("trackingNumber").GetString();
        using var request = await first.GetAsync(location);
        using var audit = await first.GetAsync($"{location}/audit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var body = await audit.Content.ReadFromJsonAsync<JsonElement>();
        var intake = await request.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, body.GetProperty("companyId").GetInt32());
        Assert.Equal(1, body.GetProperty("branchId").GetInt32());
        Assert.Equal(firstLogin.StaffId, body.GetProperty("staffId").GetString());
        Assert.Equal(trackingNumber, body.GetProperty("trackingNumber").GetString());
        Assert.Equal("ServiceRequestReceived", body.GetProperty("eventType").GetString());
        Assert.Equal(intake.GetProperty("receivedAt").GetDateTimeOffset(), body.GetProperty("occurredAt").GetDateTimeOffset());
        Assert.Equal((1L, 1L), await CountsAsync(database));

        using var foreignBranch = await second.GetAsync($"{location}/audit");
        using var foreignTracking = await second.GetAsync($"{BranchTwo}/{trackingNumber}/audit");
        using var foreignCompany = await first.GetAsync($"/api/companies/2/branches/1/service-requests/{trackingNumber}/audit");
        Assert.Equal(HttpStatusCode.Forbidden, foreignBranch.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignTracking.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, foreignCompany.StatusCode);
    }

    [PostgreSqlFact]
    public async Task FailedAuditInsertRollsBackTheAlreadyInsertedAcceptance()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        using var staff = Client(Assert.Single(server.Urls), logins.Single(login => login.BranchId == 1));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            ALTER TABLE repairtwin_e1.service_request_acceptance_audit
                ADD CONSTRAINT test_reject_audit CHECK (false) NOT VALID
            """);

        using var rejected = await AcceptAsync(staff);
        Assert.Equal(HttpStatusCode.InternalServerError, rejected.StatusCode);
        Assert.Equal((0L, 0L), await CountsAsync(database));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            ALTER TABLE repairtwin_e1.service_request_acceptance_audit DROP CONSTRAINT test_reject_audit
            """);
        using var retry = await AcceptAsync(staff);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((1L, 1L), await CountsAsync(database));
    }

    [PostgreSqlFact]
    public async Task DeferredAcceptanceFailureRollsBackBothRowsAtCommit()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        using var staff = Client(Assert.Single(server.Urls), logins.Single(login => login.BranchId == 1));
        // The test-specific constraint fails only after observing the audit row in the same transaction.
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.test_reject_acceptance() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (SELECT 1 FROM repairtwin_e1.service_request_acceptance_audit WHERE request_id = NEW.request_id) THEN
                    RAISE EXCEPTION 'test acceptance failure at commit' USING ERRCODE = '23514';
                END IF;
                RETURN NULL;
            END;
            $$;
            CREATE CONSTRAINT TRIGGER test_reject_acceptance
            AFTER INSERT ON repairtwin_e1.service_requests DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.test_reject_acceptance();
            """);

        using var rejected = await AcceptAsync(staff);
        Assert.Equal(HttpStatusCode.InternalServerError, rejected.StatusCode);
        Assert.Equal((0L, 0L), await CountsAsync(database));
    }

    [PostgreSqlFact]
    public async Task AuditMigrationPreservesExistingAcceptances()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        await using var migration = typeof(ServiceIntakeDemo).Assembly.GetManifestResourceStream("RepairTwin.Api.PostgreSql.001_branch_intake.sql")
            ?? throw new InvalidOperationException("The first migration was not embedded.");
        using var contents = new StreamReader(migration);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE SCHEMA repairtwin_e1;
            CREATE TABLE repairtwin_e1.schema_versions (version integer PRIMARY KEY);
            """ + Environment.NewLine + await contents.ReadToEndAsync() + Environment.NewLine + """
            INSERT INTO repairtwin_e1.schema_versions VALUES (1);
            INSERT INTO repairtwin_e1.service_requests
                (company_id, branch_id, device_id, received_by_staff_id, fault_description, received_at)
            VALUES (1, 1, 1, 'e1-staff-1-1', 'Existing acceptance', now());
            """);

        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        using var staff = Client(Assert.Single(server.Urls), logins.Single(login => login.BranchId == 1));
        using var existing = await staff.GetAsync($"{BranchOne}/RT-000001");
        using var historicalAudit = await staff.GetAsync($"{BranchOne}/RT-000001/audit");
        using var accepted = await AcceptAsync(staff);
        Assert.Equal(HttpStatusCode.OK, existing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, historicalAudit.StatusCode);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Equal((2L, 1L), await CountsAsync(database));
    }

    private static Task<HttpResponseMessage> AcceptAsync(HttpClient staff) =>
        staff.PostAsJsonAsync(BranchOne, new { deviceId = 1, faultDescription = "Sentetik kabul" });

    private static async Task<(long Requests, long AuditEntries)> CountsAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT (SELECT count(*) FROM repairtwin_e1.service_requests),
                   (SELECT count(*) FROM repairtwin_e1.service_request_acceptance_audit)
            """);
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        return (row.GetInt64(0), row.GetInt64(1));
    }

    private static HttpClient Client(string address, DemoBranchLogin login) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
