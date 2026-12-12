using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlIntakeIdempotencyTests
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests";
    private const string BranchTwo = "/api/companies/1/branches/2/service-requests";
    private const string StrictBranchOne = BranchOne + "/idempotent";

    [PostgreSqlFact]
    public async Task ConcurrentDuplicatesShareOneAcceptanceAndAuditEvenAfterRestart()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (firstApp, firstLogins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using (firstApp)
        {
            await firstApp.StartAsync();
            using var staff = Client(Assert.Single(firstApp.Urls), firstLogins, "e1-staff-1-1");
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var submissions = Enumerable.Range(0, 12).Select(async _ =>
            {
                await release.Task;
                return await PostAsync(staff, BranchOne, "admission:parallel-1", "Ekran açılmıyor");
            }).ToArray();
            release.SetResult();
            Assert.All(await Task.WhenAll(submissions), response => Assert.Equal(Created(BranchOne, "RT-000001"), response));
            Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
            await firstApp.StopAsync();
        }

        var (restartedApp, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = restartedApp;
        await server.StartAsync();
        using var restartedStaff = Client(Assert.Single(server.Urls), logins, "e1-staff-1-1");
        var replay = await PostAsync(restartedStaff, BranchOne, "admission:parallel-1", "Ekran açılmıyor");
        var changedPayload = await PostAsync(restartedStaff, BranchOne, "admission:parallel-1", "Cihaz ısınıyor");
        Assert.Equal(Created(BranchOne, "RT-000001"), replay);
        Assert.Equal(HttpStatusCode.Conflict, changedPayload.Status);
        Assert.Null(changedPayload.Location);
        Assert.Equal((1L, 1L, 1L), await CountsAsync(database));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.staff_memberships SET active = false
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e1-staff-1-1';
            """);
        var revokedReplay = await PostAsync(restartedStaff, BranchOne, "admission:parallel-1", "Ekran açılmıyor");
        Assert.Equal(HttpStatusCode.Forbidden, revokedReplay.Status);
        Assert.Null(revokedReplay.Location);
    }

    [PostgreSqlFact]
    public async Task ConcurrentDifferentPayloadsWithTheSameKeyHaveOneWinnerAndOneConflict()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        using var staff = Client(Assert.Single(server.Urls), logins, "e1-staff-1-1");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var submissions = new[] { "Ekran açılmıyor", "Cihaz ısınıyor" }.Select(async fault =>
        {
            await release.Task;
            return await PostAsync(staff, BranchOne, "admission:race", fault);
        }).ToArray();
        release.SetResult();
        var results = await Task.WhenAll(submissions);
        Assert.Equal(Created(BranchOne, "RT-000001"), Assert.Single(results, item => item.Status == HttpStatusCode.Created));
        Assert.Null(Assert.Single(results, item => item.Status == HttpStatusCode.Conflict).Location);
        Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
    }

    [PostgreSqlFact]
    public async Task KeysAreScopedToStaffAndBranchAndMalformedHeadersAreRejected()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e1-auditor-1-1', 'intake_operator');
            INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id) VALUES (1, 2, 'e1-staff-1-1');
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 2, 'e1-staff-1-1', 'intake_operator');
            """);
        var address = Assert.Single(server.Urls);
        using var first = Client(address, logins, "e1-staff-1-1");
        using var colleague = Client(address, logins, "e1-auditor-1-1");
        var invalid = await PostAsync(first, BranchOne, "invalid,key", "Ekran açılmıyor");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.Status);
        Assert.Equal((0L, 0L, 0L), await CountsAsync(database));

        Assert.Equal(Created(BranchOne, "RT-000001"), await PostAsync(first, BranchOne, "shared", "Ekran açılmıyor"));
        Assert.Equal(Created(BranchOne, "RT-000002"), await PostAsync(colleague, BranchOne, "shared", "Cihaz ısınıyor"));
        Assert.Equal(Created(BranchTwo, "RT-000003"), await PostAsync(first, BranchTwo, "shared", "Hoparlör çalışmıyor", deviceId: 2));
        Assert.Equal((3L, 3L, 3L), await CountsAsync(database));
    }

    [PostgreSqlFact]
    public async Task StrictRegistrationRequiresAKeyAndSharesTheLegacyLedgerAcrossRestart()
    {
        const string key = "admission:strict";
        const string fault = "Ekran açılmıyor";
        var expected = Created(BranchOne, "RT-000001");
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (firstApp, firstLogins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using (firstApp)
        {
            await firstApp.StartAsync();
            var address = Assert.Single(firstApp.Urls);
            using var staff = Client(address, firstLogins, "e1-staff-1-1");
            using var auditor = Client(address, firstLogins, "e1-auditor-1-1");
            using var otherBranch = Client(address, firstLogins, "e1-staff-1-2");

            Assert.Equal((HttpStatusCode.BadRequest, null), await PostAsync(staff, StrictBranchOne, null, fault));
            Assert.Equal((HttpStatusCode.BadRequest, null), await PostAsync(staff, StrictBranchOne, "invalid,key", fault));
            Assert.Equal((HttpStatusCode.Forbidden, null), await PostAsync(auditor, StrictBranchOne, key, fault));
            Assert.Equal((HttpStatusCode.Forbidden, null), await PostAsync(otherBranch, StrictBranchOne, key, fault));
            Assert.Equal((0L, 0L, 0L), await CountsAsync(database));

            Assert.Equal(expected, await PostAsync(staff, StrictBranchOne, key, fault));
            Assert.Equal(expected, await PostAsync(staff, BranchOne, key, fault));
            Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
            await firstApp.StopAsync();
        }

        var (restarted, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = restarted;
        await server.StartAsync();
        using var restartedStaff = Client(Assert.Single(server.Urls), logins, "e1-staff-1-1");
        Assert.Equal(expected, await PostAsync(restartedStaff, StrictBranchOne, key, fault));
        Assert.Equal((HttpStatusCode.Conflict, null), await PostAsync(restartedStaff, StrictBranchOne, key, "Cihaz ısınıyor"));
        var record = await restartedStaff.GetFromJsonAsync<JsonElement>(expected.Location!);
        Assert.Equal("RT-000001", record.GetProperty("trackingNumber").GetString());
        Assert.Equal(fault, record.GetProperty("faultDescription").GetString());
        Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
    }

    [Fact]
    public async Task SqliteRejectsStrictRegistrationWithoutCreatingAnAcceptance()
    {
        var (app, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var server = app;
        await server.StartAsync();
        using var staff = Client(Assert.Single(server.Urls), logins, "e1-staff-1-1");
        var expected = Created(BranchOne, "RT-000001");
        const string fault = "Sentetik arıza";

        Assert.Equal((HttpStatusCode.MethodNotAllowed, null), await PostAsync(staff, StrictBranchOne, "sqlite:strict", fault));
        using var before = await staff.GetAsync(expected.Location);
        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        Assert.Equal(expected, await PostAsync(staff, BranchOne, null, fault));
        using var after = await staff.GetAsync(expected.Location);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    private static (HttpStatusCode Status, string? Location) Created(string path, string trackingNumber) =>
        (HttpStatusCode.Created, $"{path}/{trackingNumber}");

    private static async Task<(HttpStatusCode Status, string? Location)> PostAsync(HttpClient client, string path, string? key,
        string faultDescription, int deviceId = 1)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { deviceId, faultDescription }) };
        if (key is not null)
        {
            Assert.True(request.Headers.TryAddWithoutValidation("Idempotency-Key", key));
        }
        using var response = await client.SendAsync(request);
        return (response.StatusCode, response.Headers.Location?.OriginalString);
    }

    private static async Task<(long Acceptances, long Audits, long Keys)> CountsAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT (SELECT count(*) FROM repairtwin_e1.service_requests),
                   (SELECT count(*) FROM repairtwin_e1.service_request_acceptance_audit),
                   (SELECT count(*) FROM repairtwin_e1.service_request_idempotency)
            """);
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        return (row.GetInt64(0), row.GetInt64(1), row.GetInt64(2));
    }

    private static HttpClient Client(string address, IReadOnlyList<DemoBranchLogin> logins, string staffId) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", logins.Single(login => login.StaffId == staffId).Token) }
    };
}
