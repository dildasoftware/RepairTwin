using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class ServiceIntakeApiTests
{
    [Fact]
    public async Task RegistersAndReadsBackIntakeThroughItsLocation()
    {
        var (application, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var app = application;
        await app.StartAsync();
        var login = logins[0];
        var path = Requests(login.CompanyId, login.BranchId);
        using var client = CreateClient(Assert.Single(app.Urls), login.Token);
        Assert.Equal(IPAddress.Loopback.ToString(), client.BaseAddress!.Host);

        using var created = await client.PostAsJsonAsync(path, new
        {
            deviceId = login.DeviceId,
            faultDescription = "  Ekran açılmıyor  ",
            condition = new { appearance = "VisibleDamage", accessories = "Kablo", note = "Kasada çatlak" }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal($"{path}/RT-000001", created.Headers.Location?.OriginalString);
        var createdBody = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RT-000001", createdBody.GetProperty("trackingNumber").GetString());

        using var found = await client.GetAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var record = await found.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RT-000001", record.GetProperty("trackingNumber").GetString());
        Assert.Equal(login.DeviceId, record.GetProperty("deviceId").GetInt32());
        Assert.Equal("Ekran açılmıyor", record.GetProperty("faultDescription").GetString());
        Assert.Equal("Received", record.GetProperty("status").GetString());
        var condition = record.GetProperty("condition");
        Assert.Equal("VisibleDamage", condition.GetProperty("appearance").GetString());
        Assert.Equal("Kablo", condition.GetProperty("accessories").GetString());
        Assert.Equal("Kasada çatlak", condition.GetProperty("note").GetString());
        var history = Assert.Single(record.GetProperty("history").EnumerateArray());
        Assert.Equal("Received", history.GetProperty("status").GetString());
        var receivedAt = record.GetProperty("receivedAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, receivedAt.Offset);
        Assert.Equal(receivedAt, history.GetProperty("changedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task RejectsInvalidIntakesAndTrackingNumbersWithoutCreatingRecords()
    {
        var (application, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var app = application;
        await app.StartAsync();
        var login = logins[0];
        var path = Requests(login.CompanyId, login.BranchId);
        using var client = CreateClient(Assert.Single(app.Urls), login.Token);

        using var invalidJson = new StringContent("{", Encoding.UTF8, "application/json");
        using var malformed = await client.PostAsync(path, invalidJson);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);

        using var blank = await client.PostAsJsonAsync(path, new { deviceId = login.DeviceId, faultDescription = " " });
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal("application/problem+json", blank.Content.Headers.ContentType?.MediaType);

        using var damageWithoutNote = await client.PostAsJsonAsync(path, new
        {
            deviceId = login.DeviceId, faultDescription = "Ekran açılmıyor", condition = new { appearance = "VisibleDamage" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, damageWithoutNote.StatusCode);

        using var missingDevice = await client.PostAsJsonAsync(path, new { deviceId = 999, faultDescription = "Ekran açılmıyor" });
        Assert.Equal(HttpStatusCode.NotFound, missingDevice.StatusCode);
        var problem = await missingDevice.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Cihaz bulunamadı", problem.GetProperty("title").GetString());

        using var malformedTracking = await client.GetAsync($"{path}/invalid");
        using var unassignedTracking = await client.GetAsync($"{path}/RT-000001");
        Assert.Equal(HttpStatusCode.NotFound, malformedTracking.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unassignedTracking.StatusCode);
    }

    [Fact]
    public Task StaffCanOnlyRegisterAndReadInTheirAssignedCompanyAndBranch() => AssertBranchAccessAsync(null);

    [PostgreSqlFact]
    public async Task StaffCanOnlyRegisterAndReadInTheirAssignedPostgreSqlCompanyAndBranch()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        await AssertBranchAccessAsync(database.ConnectionString);
    }

    private static async Task AssertBranchAccessAsync(string? postgres)
    {
        var (application, logins) = await ServiceIntakeDemo.CreateAsync(postgres);
        await using var app = application;
        await app.StartAsync();
        var first = logins.Single(login => login.StaffId == "e1-staff-1-1");
        var second = logins.Single(login => login.StaffId == "e1-staff-1-2");
        Assert.Equal(first.CompanyId, second.CompanyId);
        Assert.NotEqual(first.BranchId, second.BranchId);
        var firstPath = Requests(first.CompanyId, first.BranchId);
        var secondPath = Requests(second.CompanyId, second.BranchId);
        var unrelatedCompany = Requests(first.CompanyId + 1, first.BranchId);
        var address = Assert.Single(app.Urls);
        using var firstStaff = CreateClient(address, first.Token);
        using var secondStaff = CreateClient(address, second.Token);
        if (postgres is null)
        {
            using var inventory = await firstStaff.GetAsync($"/api/companies/{first.CompanyId}/branches/{first.BranchId}/warehouses");
            Assert.Equal(HttpStatusCode.NotFound, inventory.StatusCode);
        }
        var firstIntake = new { deviceId = first.DeviceId, faultDescription = "Ekran açılmıyor" };
        var secondIntake = new { deviceId = second.DeviceId, faultDescription = "Güç düğmesi çalışmıyor" };

        using var otherBranchWrite = await firstStaff.PostAsJsonAsync(secondPath, secondIntake);
        using var reverseBranchWrite = await secondStaff.PostAsJsonAsync(firstPath, firstIntake);
        using var otherCompanyWrite = await firstStaff.PostAsJsonAsync(unrelatedCompany, firstIntake);
        using var otherDeviceWrite = await firstStaff.PostAsJsonAsync(firstPath, secondIntake);
        Assert.Equal(HttpStatusCode.Forbidden, otherBranchWrite.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reverseBranchWrite.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherCompanyWrite.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherDeviceWrite.StatusCode);

        using var firstCreated = await firstStaff.PostAsJsonAsync(firstPath, firstIntake);
        using var secondCreated = await secondStaff.PostAsJsonAsync(secondPath, secondIntake);
        Assert.Equal(HttpStatusCode.Created, firstCreated.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondCreated.StatusCode);
        Assert.Equal($"{firstPath}/RT-000001", firstCreated.Headers.Location?.OriginalString);
        Assert.Equal($"{secondPath}/RT-000002", secondCreated.Headers.Location?.OriginalString);

        using var firstRead = await firstStaff.GetAsync(firstCreated.Headers.Location);
        using var secondRead = await secondStaff.GetAsync(secondCreated.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, firstRead.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondRead.StatusCode);
        var firstRecord = await firstRead.Content.ReadFromJsonAsync<JsonElement>();
        var secondRecord = await secondRead.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(first.DeviceId, firstRecord.GetProperty("deviceId").GetInt32());
        Assert.Equal(second.DeviceId, secondRecord.GetProperty("deviceId").GetInt32());

        using var otherBranchRead = await firstStaff.GetAsync(secondCreated.Headers.Location);
        using var reverseBranchRead = await secondStaff.GetAsync(firstCreated.Headers.Location);
        using var otherCompanyRead = await firstStaff.GetAsync($"{unrelatedCompany}/RT-000001");
        using var otherTracking = await firstStaff.GetAsync($"{firstPath}/RT-000002");
        using var reverseTracking = await secondStaff.GetAsync($"{secondPath}/RT-000001");
        Assert.Equal(HttpStatusCode.Forbidden, otherBranchRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reverseBranchRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherCompanyRead.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherTracking.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, reverseTracking.StatusCode);
    }

    [Fact]
    public async Task RequiresAValidDemoIdentityAndRetiresTheUnscopedRoutes()
    {
        var (application, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var app = application;
        await app.StartAsync();
        var login = logins[0];
        var address = Assert.Single(app.Urls);
        var path = Requests(login.CompanyId, login.BranchId);
        var intake = new { deviceId = login.DeviceId, faultDescription = "Ekran açılmıyor" };
        using var anonymous = new HttpClient { BaseAddress = new Uri(address) };
        using var invalid = CreateClient(address, new string('G', 64));
        using var staff = CreateClient(address, login.Token);

        using var anonymousWrite = await anonymous.PostAsJsonAsync(path, intake);
        using var anonymousRead = await anonymous.GetAsync($"{path}/RT-000001");
        using var invalidRead = await invalid.GetAsync($"{path}/RT-000001");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousWrite.StatusCode);
        Assert.Equal("Bearer", Assert.Single(anonymousWrite.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousRead.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, invalidRead.StatusCode);

        using var unscopedWrite = await staff.PostAsJsonAsync("/api/service-requests", intake);
        using var unscopedRead = await staff.GetAsync("/api/service-requests/RT-000001");
        Assert.Equal(HttpStatusCode.NotFound, unscopedWrite.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unscopedRead.StatusCode);
    }

    private static string Requests(int companyId, int branchId) => $"/api/companies/{companyId}/branches/{branchId}/service-requests";

    private static HttpClient CreateClient(string address, string token) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
    };
}
