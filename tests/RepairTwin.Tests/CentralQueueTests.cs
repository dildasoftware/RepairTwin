using System.Net;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class CentralQueueTests
{
    [PostgreSqlFact]
    public async Task QueueUsesStablePagesWithinTheAuthorizedBranchAndReadsCurrentStatus()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var branchOne = Login(logins, "e1-staff-1-1");
        var branchTwo = Login(logins, "e1-staff-1-2");
        using var first = Client(endpoint, branchOne);
        using var second = Client(endpoint, branchTwo);
        Assert.Empty((await first.ReadQueueAsync()).Items);

        var sameTimeLowerId = await AcceptAsync(first, branchOne.DeviceId, "Sentetik ortak zaman A");
        var outside = await AcceptAsync(second, branchTwo.DeviceId, "Sentetik ikinci şube");
        var sameTimeHigherId = await AcceptAsync(first, branchOne.DeviceId, "Sentetik ortak zaman B");
        var olderButHigherId = await AcceptAsync(first, branchOne.DeviceId, "Sentetik daha eski kabul");
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.service_requests SET received_at = '2026-01-02T10:00:00Z' WHERE request_id IN (1, 3);
            UPDATE repairtwin_e1.service_requests SET received_at = '2026-01-01T10:00:00Z' WHERE request_id = 4;
            """);
        await first.StartInspectionAsync(await first.FindAsync(sameTimeHigherId));

        var page = await first.ReadQueueAsync(limit: 1);
        var selected = Assert.Single(page.Items);
        Assert.Equal(sameTimeHigherId, selected.TrackingNumber);
        Assert.Equal(branchOne.DeviceId, selected.DeviceId);
        Assert.Equal(ServiceStatus.UnderInspection, selected.Status);
        Assert.NotNull(page.Next);

        var newlyReceived = await AcceptAsync(first, branchOne.DeviceId, "Sentetik sayfalama sırasında kabul");
        var next = await first.ReadQueueAsync(page.Next, limit: 2);
        Assert.Equal(new[] { sameTimeLowerId, olderButHigherId }, next.Items.Select(item => item.TrackingNumber));
        Assert.All(next.Items, item => Assert.Equal(ServiceStatus.Received, item.Status));
        Assert.Null(next.Next);
        Assert.Equal(newlyReceived, (await first.ReadQueueAsync()).Items[0].TrackingNumber);
        Assert.Equal(outside, Assert.Single((await second.ReadQueueAsync()).Items).TrackingNumber);
    }

    [PostgreSqlFact]
    public async Task QueueRequiresItsOwnActivePermissionAndRejectsInvalidPagination()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var branchOne = Login(logins, "e1-staff-1-1");
        using var staff = Client(endpoint, branchOne);
        using var auditor = Client(endpoint, Login(logins, "e1-auditor-1-1"));
        using var outside = new CentralIntakeClient(endpoint, companyId: 1, branchId: 2, branchOne.Token);
        var tracking = await AcceptAsync(staff, branchOne.DeviceId, "Sentetik kuyruk yetki kaydı");
        Assert.Equal(tracking, (await auditor.FindAsync(tracking)).TrackingNumber);
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => auditor.ReadQueueAsync());
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => outside.ReadQueueAsync());
        await AssertStatusAsync(HttpStatusCode.BadRequest, () => staff.ReadQueueAsync(limit: 0));
        await AssertStatusAsync(HttpStatusCode.BadRequest, () => staff.ReadQueueAsync(limit: 51));
        using var http = new HttpClient { BaseAddress = endpoint };
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", branchOne.Token);
        using var invalidCursor = await http.GetAsync("/api/companies/1/branches/1/service-requests/queue?beforeId=1");
        Assert.Equal(HttpStatusCode.BadRequest, invalidCursor.StatusCode);
        Assert.Single((await staff.ReadQueueAsync()).Items);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions WHERE permission_code = 'intake.queue.read';
            """);
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => staff.ReadQueueAsync());
        Assert.Equal(tracking, (await staff.FindAsync(tracking)).TrackingNumber);
    }

    [Fact]
    public async Task SQLiteDemoContinuesToUseTrackingLookupWithoutTheQueueEndpoint()
    {
        var (app, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var server = app;
        await server.StartAsync();
        using var client = Client(new Uri(Assert.Single(server.Urls)), Login(logins, "e1-staff-1-1"));
        await AssertStatusAsync(HttpStatusCode.NotFound, () => client.ReadQueueAsync());
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, item => item.StaffId == staffId);

    private static CentralIntakeClient Client(Uri endpoint, DemoBranchLogin login) =>
        new(endpoint, login.CompanyId, login.BranchId, login.Token);

    private static Task<string> AcceptAsync(CentralIntakeClient client, int deviceId, string fault) =>
        client.SubmitAcceptanceAsync(client.PrepareAcceptance(deviceId, fault));

    private static async Task AssertStatusAsync(HttpStatusCode status, Func<Task> operation)
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(operation);
        Assert.Equal(status, error.StatusCode);
    }
}
