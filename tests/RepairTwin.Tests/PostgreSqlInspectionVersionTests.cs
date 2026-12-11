using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlInspectionVersionTests
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests";
    private const string BranchTwo = "/api/companies/1/branches/2/service-requests";

    [PostgreSqlFact]
    public async Task ConcurrentInspectionRequestsWriteOneTransitionAndPreserveAcceptanceReplay()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var address = Assert.Single(server.Urls);
        using var first = Client(address, logins, "e1-staff-1-1");
        using var second = Client(address, logins, "e1-auditor-1-1");
        const string key = "inspection:acceptance";
        var location = await AcceptAsync(first, BranchOne, key);
        using var initial = await first.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        Assert.Equal("\"rt-1-v1\"", initial.Headers.ETag?.ToString());
        var initialRecord = await initial.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Received", initialRecord.GetProperty("status").GetString());
        Assert.Single(initialRecord.GetProperty("history").EnumerateArray());
        var originalVersion = initial.Headers.ETag!.ToString();
        Assert.Equal(HttpStatusCode.Forbidden, (await InspectAsync(second, location, originalVersion)).Status);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e1-auditor-1-1', 'intake_operator');
            """);

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var submissions = new[] { first, second }.Select(async client =>
        {
            await release.Task;
            return await InspectAsync(client, location, originalVersion);
        }).ToArray();
        release.SetResult();
        var results = await Task.WhenAll(submissions);
        var winner = Assert.Single(results, result => result.Status == HttpStatusCode.NoContent);
        Assert.Equal("\"rt-1-v2\"", winner.ETag);
        var winningStaff = results[0] == winner ? "e1-staff-1-1" : "e1-auditor-1-1";
        Assert.Single(results, result => result.Status == HttpStatusCode.PreconditionFailed);

        using var current = await first.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal("\"rt-1-v2\"", current.Headers.ETag?.ToString());
        var record = await current.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("UnderInspection", record.GetProperty("status").GetString());
        var history = record.GetProperty("history").EnumerateArray().ToArray();
        Assert.Collection(history,
            item => Assert.Equal("Received", item.GetProperty("status").GetString()),
            item => Assert.Equal("UnderInspection", item.GetProperty("status").GetString()));
        var startedAt = history[1].GetProperty("changedAt").GetDateTimeOffset();
        Assert.True(startedAt >= history[0].GetProperty("changedAt").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await InspectAsync(first, location, originalVersion)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await InspectAsync(first, location, "\"rt-1-v2\"")).Status);
        Assert.Equal(location, await AcceptAsync(first, BranchOne, key));

        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT r.version, i.company_id, i.branch_id, i.started_by_staff_id, i.started_at,
                   (SELECT count(*) FROM repairtwin_e1.service_requests),
                   (SELECT count(*) FROM repairtwin_e1.service_request_acceptance_audit),
                   (SELECT count(*) FROM repairtwin_e1.service_request_idempotency)
            FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.service_request_inspections i USING (request_id)
            """);
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        Assert.Equal(2, row.GetInt32(0));
        Assert.Equal(1, row.GetInt32(1));
        Assert.Equal(1, row.GetInt32(2));
        Assert.Equal(winningStaff, row.GetString(3));
        Assert.Equal(startedAt, row.GetFieldValue<DateTimeOffset>(4));
        Assert.Equal(1L, row.GetInt64(5));
        Assert.Equal(1L, row.GetInt64(6));
        Assert.Equal(1L, row.GetInt64(7));
        Assert.False(await row.ReadAsync());
    }

    [PostgreSqlFact]
    public async Task InspectionRequiresStrongPreconditionAndBranchOperatorPermission()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var address = Assert.Single(server.Urls);
        using var staff = Client(address, logins, "e1-staff-1-1");
        using var auditor = Client(address, logins, "e1-auditor-1-1");
        using var foreignBranchStaff = Client(address, logins, "e1-staff-1-2");
        using var anonymous = new HttpClient { BaseAddress = new Uri(address) };
        var location = await AcceptAsync(staff, BranchOne, "inspection:authorization");
        var foreignLocation = await AcceptAsync(foreignBranchStaff, BranchTwo, "inspection:foreign", 2, "RT-000002");
        using var foreign = await foreignBranchStaff.GetAsync(foreignLocation);
        Assert.Equal(HttpStatusCode.OK, foreign.StatusCode);
        Assert.Equal("\"rt-2-v1\"", foreign.Headers.ETag?.ToString());
        const string version = "\"rt-1-v1\"";

        Assert.Equal(HttpStatusCode.Unauthorized, (await InspectAsync(anonymous, location, version)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await InspectAsync(auditor, location, version)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await InspectAsync(foreignBranchStaff, location, version)).Status);
        var guessedLocation = $"{BranchTwo}/{location.Split('/')[^1]}";
        Assert.Equal(HttpStatusCode.NotFound, (await InspectAsync(foreignBranchStaff, guessedLocation, version)).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await InspectAsync(staff, location, foreign.Headers.ETag!.ToString())).Status);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await InspectAsync(staff, location, null)).Status);
        foreach (var invalid in new[] { "rt-1-v1", "W/\"rt-1-v1\"", "*", "\"rt-1-v1\", \"rt-1-v2\"" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await InspectAsync(staff, location, invalid)).Status);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await InspectAsync(staff, location, version, "Repaired")).Status);

        using var unchanged = await staff.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(version, unchanged.Headers.ETag?.ToString());
        var record = await unchanged.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Received", record.GetProperty("status").GetString());
        Assert.Single(record.GetProperty("history").EnumerateArray());

        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("SELECT count(*) FROM repairtwin_e1.service_request_inspections");
        Assert.Equal(0L, await command.ExecuteScalarAsync());

        // A revision of an acceptance can leave its workflow status unchanged.
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString,
            "UPDATE repairtwin_e1.service_requests SET version = 2 WHERE request_id = 1;");
        Assert.Equal((HttpStatusCode.NoContent, "\"rt-1-v3\""), await InspectAsync(staff, location, "\"rt-1-v2\""));
    }

    private static HttpClient Client(string address, IReadOnlyList<DemoBranchLogin> logins, string staffId) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", logins.Single(login => login.StaffId == staffId).Token) }
    };

    private static async Task<string> AcceptAsync(HttpClient client, string path, string key, int deviceId = 1,
        string trackingNumber = "RT-000001")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { deviceId, faultDescription = "Cihaz açılmıyor" })
        };
        request.Headers.Add("Idempotency-Key", key);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{path}/{trackingNumber}", response.Headers.Location?.OriginalString);
        return response.Headers.Location!.OriginalString;
    }

    private static async Task<(HttpStatusCode Status, string? ETag)> InspectAsync(HttpClient client, string path, string? version,
        string status = "UnderInspection")
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, path) { Content = JsonContent.Create(new { status }) };
        if (version is not null)
        {
            Assert.True(request.Headers.TryAddWithoutValidation("If-Match", version));
        }
        using var response = await client.SendAsync(request);
        return (response.StatusCode, response.Headers.ETag?.ToString());
    }
}
