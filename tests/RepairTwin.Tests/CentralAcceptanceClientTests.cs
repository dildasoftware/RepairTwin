using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class CentralAcceptanceClientTests
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests";
    private const string StrictBranchOne = BranchOne + "/idempotent";
    private const string FirstTrackingNumber = "RT-000001";
    private const string FirstLocation = BranchOne + "/" + FirstTrackingNumber;

    [PostgreSqlFact]
    public async Task ResubmittingAfterAClosedConnectionKeepsOneAcceptanceAndItsCondition()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (application, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = application;
        var createAttempts = 0;
        server.Use(async (context, next) =>
        {
            if (!HttpMethods.IsPost(context.Request.Method) || context.Request.Path != StrictBranchOne ||
                Interlocked.Increment(ref createAttempts) != 1)
            {
                await next(context);
                return;
            }

            // Commit a real PostgreSQL acceptance, then close the HTTP connection before its result is sent.
            var network = context.Response.Body;
            await using var buffered = new MemoryStream();
            context.Response.Body = buffered;
            await next(context);
            context.Response.Body = network;
            context.Abort();
        });
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var login = Assert.Single(logins, item => item.StaffId == "e1-staff-1-1");
        using var original = new CentralIntakeClient(endpoint, login.CompanyId, login.BranchId, login.Token);
        using var sameScope = new CentralIntakeClient(endpoint, login.CompanyId, login.BranchId, login.Token);
        const string fault = "Sentetik ekran kesilmesi";
        var condition = new IntakeConditionInput(DeviceAppearance.VisibleDamage, "Sentetik güç kablosu", "Kasada sentetik çatlak");
        var submission = original.PrepareAcceptance(login.DeviceId, fault, condition);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sameScope.SubmitAcceptanceAsync(submission));
        Assert.Equal((0L, 0L, 0L), await CountsAsync(database));

        await Assert.ThrowsAsync<HttpRequestException>(() => original.SubmitAcceptanceAsync(submission));
        Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
        var trackingNumber = await original.SubmitAcceptanceAsync(submission);
        Assert.Equal(FirstTrackingNumber, trackingNumber);
        Assert.Equal(2, Volatile.Read(ref createAttempts));
        Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
        var record = await original.FindAsync(trackingNumber);
        Assert.Equal(fault, record.FaultDescription);
        Assert.Equal(login.DeviceId, record.DeviceId);
        Assert.Equal(ServiceStatus.Received, record.Status);

        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT appearance, accessories, condition_note
            FROM repairtwin_e1.service_requests WHERE company_id = 1 AND branch_id = 1 AND request_id = 1
            """);
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        Assert.Equal((int)condition.Appearance, row.GetInt32(0));
        Assert.Equal(condition.Accessories, row.GetString(1));
        Assert.Equal(condition.Note, row.GetString(2));
        Assert.False(await row.ReadAsync());
    }

    [Fact]
    public async Task TheCentralClientCannotCreateAnAcceptanceThroughTheSqliteProfile()
    {
        var (application, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var server = application;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var login = Assert.Single(logins, item => item.StaffId == "e1-staff-1-1");
        using var client = new CentralIntakeClient(endpoint, login.CompanyId, login.BranchId, login.Token);
        var submission = client.PrepareAcceptance(login.DeviceId, "Sentetik SQLite kabulü");

        var rejected = await Assert.ThrowsAsync<HttpRequestException>(() => client.SubmitAcceptanceAsync(submission));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, rejected.StatusCode);
        var notCreated = await Assert.ThrowsAsync<HttpRequestException>(() => client.FindAsync(FirstTrackingNumber));
        Assert.Equal(HttpStatusCode.NotFound, notCreated.StatusCode);

        using var legacy = new HttpClient { BaseAddress = endpoint };
        legacy.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        using var created = await legacy.PostAsJsonAsync(BranchOne, new { deviceId = login.DeviceId, faultDescription = "Sentetik mevcut akış" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(FirstLocation, created.Headers.Location?.OriginalString);
    }

    [PostgreSqlFact]
    public async Task OnlyTheAuthorizedOriginalActorCanRecoverTheTrackingNumberAfterRestart()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (initial, loginList) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        string reference;
        string oldToken;
        await using (initial)
        {
            await initial.StartAsync();
            var login = Assert.Single(loginList, person => person.StaffId == "e1-staff-1-1");
            oldToken = login.Token;
            using var client = new CentralIntakeClient(new Uri(Assert.Single(initial.Urls)), 1, 1, oldToken);
            var submission = client.PrepareAcceptance(login.DeviceId, "Sentetik sonucu kurtarma kaydı");
            reference = submission.RecoveryReference;
            Assert.Null(await client.FindAcceptanceOutcomeAsync(reference));
            Assert.Equal((0L, 0L, 0L), await CountsAsync(database));
            Assert.Equal(FirstTrackingNumber, await client.SubmitAcceptanceAsync(submission));
        }

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e1-auditor-1-1', 'intake_operator');
            """);
        var (restarted, currentLogins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = restarted;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var currentToken = Assert.Single(currentLogins, person => person.StaffId == "e1-staff-1-1").Token;
        using var original = new CentralIntakeClient(endpoint, 1, 1, currentToken);
        using var expired = new CentralIntakeClient(endpoint, 1, 1, oldToken);
        using var colleague = new CentralIntakeClient(endpoint, 1, 1,
            Assert.Single(currentLogins, person => person.StaffId == "e1-auditor-1-1").Token);
        using var outside = new CentralIntakeClient(endpoint, 1, 2,
            Assert.Single(currentLogins, person => person.StaffId == "e1-staff-1-2").Token);

        Assert.Equal(FirstTrackingNumber, await original.FindAcceptanceOutcomeAsync(reference));
        Assert.Null(await colleague.FindAcceptanceOutcomeAsync(reference));
        Assert.Null(await outside.FindAcceptanceOutcomeAsync(reference));
        var unauthorized = await Assert.ThrowsAsync<HttpRequestException>(() => expired.FindAcceptanceOutcomeAsync(reference));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var http = new HttpClient { BaseAddress = endpoint };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", currentToken);
        using var missing = await http.GetAsync(BranchOne + "/acceptance-outcome");
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var lookup = new HttpRequestMessage(HttpMethod.Get, BranchOne + "/acceptance-outcome");
        lookup.Headers.Add("Idempotency-Key", reference);
        using var confirmed = await http.SendAsync(lookup);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.True(confirmed.Headers.CacheControl?.NoStore);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.staff_memberships SET active = false
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e1-staff-1-1';
            """);
        var revoked = await Assert.ThrowsAsync<HttpRequestException>(() => original.FindAcceptanceOutcomeAsync(reference));
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        Assert.Equal((1L, 1L, 1L), await CountsAsync(database));
    }

    [Theory]
    [InlineData(200, FirstTrackingNumber, FirstLocation)]
    [InlineData(201, null, FirstLocation)]
    [InlineData(201, "RT-1", FirstLocation)]
    [InlineData(201, FirstTrackingNumber, null)]
    [InlineData(201, FirstTrackingNumber, BranchOne + "/RT-000002")]
    [InlineData(201, FirstTrackingNumber, "/api/companies/1/branches/2/service-requests/RT-000001")]
    [InlineData(201, FirstTrackingNumber, "http://127.0.0.1:8080" + FirstLocation)]
    public async Task UnexpectedSuccessResponsesAreNotAccepted(int status, string? trackingNumber, string? location)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var server = builder.Build();
        server.MapPost(StrictBranchOne, async (HttpContext context) =>
        {
            context.Response.StatusCode = status;
            if (location is not null)
            {
                context.Response.Headers.Location = location;
            }
            await context.Response.WriteAsJsonAsync(new { trackingNumber });
        });
        await server.StartAsync();

        using var client = new CentralIntakeClient(new Uri(Assert.Single(server.Urls)), 1, 1, new string('A', 64));
        var submission = client.PrepareAcceptance(1, "Sentetik ekran arızası");
        await Assert.ThrowsAsync<InvalidDataException>(() => client.SubmitAcceptanceAsync(submission));
    }

    [Fact]
    public async Task CreatedWithInvalidJsonIsNotAccepted()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var server = builder.Build();
        server.MapPost(StrictBranchOne, (HttpContext context) =>
        {
            context.Response.StatusCode = StatusCodes.Status201Created;
            context.Response.Headers.Location = FirstLocation;
            context.Response.ContentType = "application/json";
            return context.Response.WriteAsync("{");
        });
        await server.StartAsync();

        using var client = new CentralIntakeClient(new Uri(Assert.Single(server.Urls)), 1, 1, new string('A', 64));
        var submission = client.PrepareAcceptance(1, "Sentetik ekran arızası");
        await Assert.ThrowsAsync<JsonException>(() => client.SubmitAcceptanceAsync(submission));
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
}
