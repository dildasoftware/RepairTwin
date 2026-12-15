using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class CentralDeviceDirectoryClientTests
{
    private const string DevicesPath = "/api/companies/1/branches/1/devices";
    private static readonly string Token = new('A', 64);

    [Theory]
    [InlineData(0, 40)]
    [InlineData(-1, 40)]
    [InlineData(null, 0)]
    [InlineData(null, 101)]
    public async Task RejectsAnInvalidDevicePageBeforeSendingAnyRequest(int? afterDeviceId, int limit)
    {
        using var client = new CentralIntakeClient(new Uri("http://127.0.0.1:9"), 1, 1, Token);
        await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(() => client.ReadDevicesAsync(afterDeviceId, limit));
    }

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 101, 0)]
    [InlineData(1, 20, -1)]
    public async Task RejectsAnInvalidHistoryPageBeforeSendingAnyRequest(int deviceId, int limit, int beforeId)
    {
        using var client = new CentralIntakeClient(new Uri("http://127.0.0.1:9"), 1, 1, Token);
        var cursor = beforeId == 0 ? null : new IntakeQueueCursor(DateTimeOffset.UnixEpoch, beforeId);
        await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(() => client.ReadDeviceHistoryAsync(deviceId, cursor, limit));
    }

    [Theory]
    [InlineData("""{"items":[{"deviceId":2,"model":"A"},{"deviceId":1,"model":"B"}],"afterDeviceId":null}""")]
    [InlineData("""{"items":[{"deviceId":1,"model":"A"}],"afterDeviceId":7}""")]
    [InlineData("""{"items":[],"afterDeviceId":1}""")]
    [InlineData("""{"items":[{"deviceId":1,"model":" "}],"afterDeviceId":null}""")]
    [InlineData("""{"items":[{"deviceId":1,"model":"A","customerId":4}],"afterDeviceId":null}""")]
    [InlineData("""{"items":[{"deviceId":1,"model":"A","customerName":"Sahipsiz ad"}],"afterDeviceId":null}""")]
    [InlineData("""{"afterDeviceId":null}""")]
    public async Task RejectsAnInconsistentDevicePageFromTheServer(string body)
    {
        await using var server = await StartAsync(DevicesPath, body);
        using var client = new CentralIntakeClient(new Uri(Assert.Single(server.Urls)), 1, 1, Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadDevicesAsync());
    }

    [Theory]
    [InlineData("""{"device":{"deviceId":2,"model":"A"},"visits":[],"nextCursor":null}""")]
    [InlineData("""{"device":{"deviceId":1,"model":"A"},"visits":[{"trackingNumber":"RT-1","receivedAt":"2026-12-15T10:00:00Z","status":"Received"}],"nextCursor":null}""")]
    [InlineData("""{"device":{"deviceId":1,"model":"A"},"visits":[{"trackingNumber":"../RT-000001","receivedAt":"2026-12-15T10:00:00Z","status":"Received"}],"nextCursor":null}""")]
    [InlineData("""{"device":{"deviceId":1,"model":"A"},"visits":[],"nextCursor":{"receivedAt":"2026-12-15T10:00:00Z","requestId":1}}""")]
    [InlineData("""{"visits":[],"nextCursor":null}""")]
    public async Task RejectsServiceHistoryThatDoesNotBelongToTheSelectedDevice(string body)
    {
        await using var server = await StartAsync(DevicesPath + "/1/service-history", body);
        using var client = new CentralIntakeClient(new Uri(Assert.Single(server.Urls)), 1, 1, Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadDeviceHistoryAsync(1));
    }

    [PostgreSqlFact]
    public async Task DesktopClientPagesBranchDevicesAndHistoryWithinItsPermissionScope()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var first = Login(logins, "e1-staff-1-1");
        var second = Login(logins, "e1-staff-1-2");
        var auditor = Login(logins, "e1-auditor-1-1");
        using var desk = new CentralIntakeClient(origin, first.CompanyId, first.BranchId, first.Token);
        using var outside = new CentralIntakeClient(origin, second.CompanyId, second.BranchId, second.Token);
        using var wrongScope = new CentralIntakeClient(origin, first.CompanyId, second.BranchId, first.Token);
        using var inspector = new CentralIntakeClient(origin, auditor.CompanyId, auditor.BranchId, auditor.Token);
        using var anonymous = new CentralIntakeClient(origin, first.CompanyId, first.BranchId, new string('B', 64));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.devices (company_id, branch_id, device_id, model) VALUES (1, 1, 3, 'Eski bağlantısız cihaz');
            """);

        var firstPage = await desk.ReadDevicesAsync(limit: 1);
        var linked = Assert.Single(firstPage.Items);
        Assert.Equal((first.DeviceId, "E2-DEMO-001", "Sentetik Müşteri 1"), (linked.DeviceId, linked.SerialNumber, linked.CustomerName));
        Assert.NotNull(linked.CustomerId);
        var laterPage = await desk.ReadDevicesAsync(firstPage.AfterDeviceId, limit: 1);
        var legacy = Assert.Single(laterPage.Items);
        Assert.Equal((3, (int?)null, (string?)null), (legacy.DeviceId, legacy.CustomerId, legacy.CustomerName));
        Assert.Null(laterPage.AfterDeviceId);
        Assert.Equal("Sentetik Müşteri 2", Assert.Single((await outside.ReadDevicesAsync()).Items).CustomerName);

        var empty = await desk.ReadDeviceHistoryAsync(3);
        Assert.Equal((legacy, 0, (IntakeQueueCursor?)null), (empty.Device, empty.Visits.Count, empty.NextCursor));
        var older = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(first.DeviceId, "Sentetik ilk ziyaret"));
        await desk.StartInspectionAsync(await desk.FindAsync(older));
        var newer = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(first.DeviceId, "Sentetik ikinci ziyaret"));
        await outside.SubmitAcceptanceAsync(outside.PrepareAcceptance(second.DeviceId, "Diğer şube ziyareti"));

        var latest = await desk.ReadDeviceHistoryAsync(first.DeviceId, limit: 1);
        Assert.Equal(linked, latest.Device);
        Assert.Equal((newer, ServiceStatus.Received), (Assert.Single(latest.Visits).TrackingNumber, latest.Visits[0].Status));
        Assert.NotNull(latest.NextCursor);
        var earlier = await desk.ReadDeviceHistoryAsync(first.DeviceId, latest.NextCursor, limit: 1);
        Assert.Equal((older, ServiceStatus.UnderInspection), (Assert.Single(earlier.Visits).TrackingNumber, earlier.Visits[0].Status));
        Assert.Null(earlier.NextCursor);
        Assert.Equal(older, (await desk.FindAsync(Assert.Single(earlier.Visits).TrackingNumber)).TrackingNumber);

        await AssertStatusAsync(HttpStatusCode.NotFound, () => desk.ReadDeviceHistoryAsync(second.DeviceId));
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => wrongScope.ReadDevicesAsync());
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => wrongScope.ReadDeviceHistoryAsync(second.DeviceId));
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => inspector.ReadDevicesAsync());
        await AssertStatusAsync(HttpStatusCode.Unauthorized, () => anonymous.ReadDevicesAsync());

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions
            WHERE role_code = 'intake_operator' AND permission_code = 'customer.read';
            """);
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => desk.ReadDevicesAsync());
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => desk.ReadDeviceHistoryAsync(first.DeviceId));
        Assert.Equal(newer, (await desk.FindAsync(newer)).TrackingNumber);
    }

    private static async Task<WebApplication> StartAsync(string path, string body)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        var server = builder.Build();
        server.MapGet(path, () => Results.Text(body, "application/json"));
        await server.StartAsync();
        return server;
    }

    private static async Task AssertStatusAsync(HttpStatusCode expected, Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(action);
        Assert.Equal(expected, error.StatusCode);
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);
}
