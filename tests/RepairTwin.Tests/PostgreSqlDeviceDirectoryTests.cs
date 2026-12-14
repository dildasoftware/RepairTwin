using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlDeviceDirectoryTests
{
    private const string FirstPath = "/api/companies/1/branches/1/devices";
    private const string SecondPath = "/api/companies/1/branches/2/devices";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<ServiceStatus>(allowIntegerValues: false) }
    };

    [PostgreSqlFact]
    public async Task DeviceDirectoryAndServiceHistoryFollowBranchScopeAndStablePagination()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var first = Login(logins, "e1-staff-1-1");
        var second = Login(logins, "e1-staff-1-2");
        using var desk = new CentralIntakeClient(origin, first.CompanyId, first.BranchId, first.Token);
        using var browser = Client(origin, first);
        using var outside = Client(origin, second);
        using var inspector = Client(origin, Login(logins, "e1-auditor-1-1"));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.devices (company_id, branch_id, device_id, model) VALUES (1, 1, 3, 'Eski bağlantısız cihaz');
            """);
        var firstPage = await browser.GetFromJsonAsync<CentralDevicePage>(FirstPath + "?limit=1", Json);
        Assert.NotNull(firstPage);
        var sample = Assert.Single(firstPage.Items);
        Assert.Equal((1, "E2-DEMO-001", "Sentetik Müşteri 1"), (sample.DeviceId, sample.SerialNumber, sample.CustomerName));
        Assert.Equal(1, firstPage.AfterDeviceId);
        var later = await browser.GetFromJsonAsync<CentralDevicePage>(FirstPath + "?afterDeviceId=1", Json);
        var legacy = Assert.Single(later!.Items);
        Assert.Equal(3, legacy.DeviceId);
        Assert.Null(legacy.CustomerName);
        Assert.Null(legacy.CustomerId);
        Assert.Null(later.AfterDeviceId);
        var secondPage = await outside.GetFromJsonAsync<CentralDevicePage>(SecondPath, Json);
        Assert.Equal("Sentetik Müşteri 2", Assert.Single(secondPage!.Items).CustomerName);
        await AssertStatusAsync(outside.GetAsync(FirstPath), HttpStatusCode.Forbidden);
        await AssertStatusAsync(inspector.GetAsync(FirstPath), HttpStatusCode.Forbidden);
        await AssertStatusAsync(browser.GetAsync($"{FirstPath}/2/service-history"), HttpStatusCode.NotFound);
        await AssertStatusAsync(browser.GetAsync($"{FirstPath}/1/service-history?beforeId=1"), HttpStatusCode.BadRequest);

        var previous = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(first.DeviceId, "İlk sentetik kabul"));
        await desk.StartInspectionAsync(await desk.FindAsync(previous));
        var newest = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(first.DeviceId, "İkinci sentetik kabul"));
        var historyPath = $"{FirstPath}/1/service-history";
        using var response = await browser.GetAsync(historyPath + "?limit=1");
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var history = await response.Content.ReadFromJsonAsync<CentralDeviceServiceHistory>(Json);
        Assert.NotNull(history?.NextCursor);
        Assert.Equal(sample, history.Device);
        Assert.Equal(newest, Assert.Single(history.Visits).TrackingNumber);
        var cutoff = Uri.EscapeDataString(history.NextCursor.ReceivedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        var before = await browser.GetFromJsonAsync<CentralDeviceServiceHistory>(
            $"{historyPath}?beforeReceivedAt={cutoff}&beforeId={history.NextCursor.RequestId}", Json);
        var earlier = Assert.Single(before!.Visits);
        Assert.Equal(previous, earlier.TrackingNumber);
        Assert.Equal(ServiceStatus.UnderInspection, earlier.Status);
        Assert.Null(before.NextCursor);

        var wrongCustomer = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.devices SET customer_id = (
                SELECT customer_id FROM repairtwin_e1.customer_branch_links WHERE company_id = 1 AND branch_id = 2
            ) WHERE company_id = 1 AND branch_id = 1 AND device_id = 1;
            """));
        Assert.Equal("device_customer_branch_scope", wrongCustomer.ConstraintName);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions
            WHERE role_code = 'intake_operator' AND permission_code = 'customer.read';
            """);
        await AssertStatusAsync(browser.GetAsync(historyPath), HttpStatusCode.Forbidden);
        Assert.Equal(newest, (await desk.FindAsync(newest)).TrackingNumber);
    }

    private static async Task AssertStatusAsync(Task<HttpResponseMessage> pending, HttpStatusCode status)
    {
        using var response = await pending;
        Assert.Equal(status, response.StatusCode);
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static HttpClient Client(Uri origin, DemoBranchLogin login) => new()
    {
        BaseAddress = origin,
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
