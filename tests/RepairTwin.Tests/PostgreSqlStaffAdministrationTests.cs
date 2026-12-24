using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>ADR-001, 3. dilim: şube yöneticisinin personel/rol yönetimi ve personelin kendi parolasını değiştirmesi.</summary>
public sealed class PostgreSqlStaffAdministrationTests
{
    private const string SessionsPath = "/api/auth/sessions";
    private const string StaffPath = "/api/companies/1/branches/1/staff";

    [PostgreSqlFact]
    public async Task BranchManagerAddsChangesDeactivatesAndResetsStaffWithinOwnBranchOnly()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var managerPassword = NewPassword();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e3-manager-1-1", managerPassword);
        var endpoint = new Uri(Assert.Single(server.Urls));
        using var anonymous = new HttpClient { BaseAddress = endpoint };
        using var manager = Bearer(endpoint, await SignInAsync(anonymous, "e3-manager-1-1", managerPassword));

        var operatorLogin = logins.Single(login => login.StaffId == "e1-staff-1-1");
        using (var operatorClient = Bearer(endpoint, operatorLogin.Token))
        using (var forbidden = await operatorClient.GetAsync(StaffPath))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        using (var otherBranch = await manager.GetAsync("/api/companies/1/branches/2/staff"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, otherBranch.StatusCode);
        }

        using (var list = await manager.GetAsync(StaffPath))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            var body = await list.Content.ReadAsStringAsync();
            Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
            var json = JsonDocument.Parse(body).RootElement;
            Assert.Contains("branch_manager", json.GetProperty("availableRoles").EnumerateArray().Select(role => role.GetString()));
            var operatorRow = json.GetProperty("staff").EnumerateArray().Single(row => row.GetProperty("staffId").GetString() == "e1-staff-1-1");
            Assert.Equal(["intake_operator"], operatorRow.GetProperty("roles").EnumerateArray().Select(role => role.GetString()!).ToArray());
            Assert.DoesNotContain(json.GetProperty("staff").EnumerateArray(), row => row.GetProperty("staffId").GetString() == "e1-staff-1-2");
        }

        var firstPassword = NewPassword();
        await AssertStatusAsync(HttpStatusCode.BadRequest, manager.PostAsJsonAsync(StaffPath, new { staffId = "Büyük Harf", roles = new[] { "intake_operator" }, password = firstPassword }));
        await AssertStatusAsync(HttpStatusCode.BadRequest, manager.PostAsJsonAsync(StaffPath, new { staffId = "yeni.kabul", roles = new[] { "intake_operator" }, password = "kisa" }));
        await AssertStatusAsync(HttpStatusCode.BadRequest, manager.PostAsJsonAsync(StaffPath, new { staffId = "yeni.kabul", roles = new[] { "super_admin" }, password = firstPassword }));
        await AssertStatusAsync(HttpStatusCode.Created, manager.PostAsJsonAsync(StaffPath,
            new { staffId = "yeni.kabul", roles = new[] { "intake_operator", "repair_technician" }, password = firstPassword, displayName = "Sentetik Yeni Personel" }));
        await AssertStatusAsync(HttpStatusCode.Conflict, manager.PostAsJsonAsync(StaffPath, new { staffId = "yeni.kabul", roles = Array.Empty<string>(), password = firstPassword }));
        await AssertStatusAsync(HttpStatusCode.Conflict, manager.PostAsJsonAsync(StaffPath, new { staffId = "e1-staff-1-2", roles = Array.Empty<string>(), password = firstPassword }));

        // Yeni personel kendi parolasıyla girer ve rolünün izin verdiği işi yapar; teknisyen olarak atölye listesinde görünür.
        var newcomerToken = await SignInAsync(anonymous, "yeni.kabul", firstPassword);
        using var newcomer = Bearer(endpoint, newcomerToken);
        using (var technicians = await newcomer.GetAsync("/api/companies/1/branches/1/workshop/technicians"))
        {
            Assert.Contains("Sentetik Yeni Personel", await technicians.Content.ReadAsStringAsync());
        }

        using var intake = await newcomer.PostAsJsonAsync("/api/companies/1/branches/1/service-requests",
            new { deviceId = operatorLogin.DeviceId, faultDescription = "Sentetik yönetim testi arızası" });
        Assert.Equal(HttpStatusCode.Created, intake.StatusCode);
        var trackingRoute = Assert.IsType<Uri>(intake.Headers.Location).OriginalString;
        using var link = await newcomer.PostAsync(trackingRoute + "/tracking-links", null);
        var linkPath = (await link.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;

        // Kendini kilitleme koruması.
        await AssertStatusAsync(HttpStatusCode.Conflict, manager.PutAsJsonAsync(StaffPath + "/e3-manager-1-1/roles", new { roles = new[] { "intake_operator" } }));
        await AssertStatusAsync(HttpStatusCode.Conflict, manager.PutAsJsonAsync(StaffPath + "/e3-manager-1-1/active", new { active = false }));
        await AssertStatusAsync(HttpStatusCode.NotFound, manager.PutAsJsonAsync(StaffPath + "/e1-staff-1-2/active", new { active = false }));

        await AssertStatusAsync(HttpStatusCode.NoContent, manager.PutAsJsonAsync(StaffPath + "/yeni.kabul/roles", new { roles = new[] { "acceptance_auditor" } }));
        using (var noLongerOperator = await newcomer.PostAsJsonAsync("/api/companies/1/branches/1/service-requests",
            new { deviceId = operatorLogin.DeviceId, faultDescription = "Sentetik ikinci arıza" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, noLongerOperator.StatusCode);
        }

        // Pasifleştirme açık oturumu hemen kapatır ve girişi engeller; müşteriye verilen bağlantı çalışmaya devam eder.
        await AssertStatusAsync(HttpStatusCode.NoContent, manager.PutAsJsonAsync(StaffPath + "/yeni.kabul/active", new { active = false }));
        await AssertStatusAsync(HttpStatusCode.Unauthorized, newcomer.DeleteAsync(SessionsPath + "/current"));
        await AssertStatusAsync(HttpStatusCode.Unauthorized, SignInRawAsync(anonymous, "yeni.kabul", firstPassword));
        await AssertStatusAsync(HttpStatusCode.OK, anonymous.GetAsync(linkPath));
        await AssertStatusAsync(HttpStatusCode.NoContent, manager.PutAsJsonAsync(StaffPath + "/yeni.kabul/active", new { active = true }));

        var resetPassword = NewPassword();
        await AssertStatusAsync(HttpStatusCode.BadRequest, manager.PostAsJsonAsync(StaffPath + "/yeni.kabul/password", new { newPassword = "kisa" }));
        await AssertStatusAsync(HttpStatusCode.NoContent, manager.PostAsJsonAsync(StaffPath + "/yeni.kabul/password", new { newPassword = resetPassword }));
        await AssertStatusAsync(HttpStatusCode.Unauthorized, SignInRawAsync(anonymous, "yeni.kabul", firstPassword));
        await SignInAsync(anonymous, "yeni.kabul", resetPassword);

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var events = new NpgsqlCommand("""
            SELECT string_agg(action, ',' ORDER BY event_id) FROM repairtwin_e1.staff_admin_events WHERE actor_staff_id = 'e3-manager-1-1'
            """, connection);
        Assert.Equal("staff_added,roles_changed,deactivated,reactivated,password_reset", await events.ExecuteScalarAsync());
    }

    [PostgreSqlFact]
    public async Task StaffChangesOwnPasswordKeepingOnlyTheCurrentSession()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);
        var endpoint = new Uri(Assert.Single(server.Urls));
        using var anonymous = new HttpClient { BaseAddress = endpoint };
        using var current = Bearer(endpoint, await SignInAsync(anonymous, "e1-staff-1-1", password));
        using var other = Bearer(endpoint, await SignInAsync(anonymous, "e1-staff-1-1", password));
        var next = NewPassword();

        await AssertStatusAsync(HttpStatusCode.Unauthorized, anonymous.PostAsJsonAsync("/api/auth/password", new { currentPassword = password, newPassword = next }));
        await AssertStatusAsync(HttpStatusCode.BadRequest, current.PostAsJsonAsync("/api/auth/password", new { currentPassword = password, newPassword = "kisa" }));
        await AssertStatusAsync(HttpStatusCode.Forbidden, current.PostAsJsonAsync("/api/auth/password", new { currentPassword = "yanlis-" + password, newPassword = next }));
        using (var demo = Bearer(endpoint, logins.Single(login => login.StaffId == "e1-staff-1-1").Token))
        {
            await AssertStatusAsync(HttpStatusCode.Forbidden, demo.PostAsJsonAsync("/api/auth/password", new { currentPassword = password, newPassword = next }));
        }

        await AssertStatusAsync(HttpStatusCode.NoContent, current.PostAsJsonAsync("/api/auth/password", new { currentPassword = password, newPassword = next }));
        await AssertStatusAsync(HttpStatusCode.Unauthorized, other.DeleteAsync(SessionsPath + "/current"));
        await AssertStatusAsync(HttpStatusCode.Unauthorized, SignInRawAsync(anonymous, "e1-staff-1-1", password));
        await SignInAsync(anonymous, "e1-staff-1-1", next);
        await AssertStatusAsync(HttpStatusCode.NoContent, current.DeleteAsync(SessionsPath + "/current"));

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var events = new NpgsqlCommand("""
            SELECT count(*) FILTER (WHERE event_kind = 'password_changed'), count(*) FILTER (WHERE event_kind = 'password_change_rejected'),
                   (SELECT failed_attempts FROM repairtwin_e1.staff_credentials WHERE staff_id = 'e1-staff-1-1')
            FROM repairtwin_e1.staff_auth_events WHERE staff_id = 'e1-staff-1-1'
            """, connection);
        await using var row = await events.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        Assert.Equal(1L, row.GetInt64(0));
        // Yalnız yanlış mevcut parola denemesi kaydedilir; demo anahtarının personel oturumu yoktur, kayıt üretmez.
        Assert.Equal(1L, row.GetInt64(1));
        Assert.Equal(0, row.GetInt32(2));
    }

    [PostgreSqlFact]
    public async Task DesktopClientManagesStaffAndShowsServerReasonsInTurkish()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var managerPassword = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e3-manager-1-1", managerPassword);
        var endpoint = new Uri(Assert.Single(server.Urls));
        using var manager = Assert.IsType<CentralIntakeClient>(
            await CentralIntakeClient.SignInAsync(endpoint, 1, 1, "e3-manager-1-1", managerPassword));

        var directory = await manager.ReadStaffAsync();
        Assert.Contains("quality_inspector", directory.AvailableRoles);
        Assert.Contains(directory.Staff, member => member is { StaffId: "e3-manager-1-1", Active: true, HasPassword: true, Locked: false });

        var initial = NewPassword();
        await manager.AddStaffAsync("kalite.yeni", ["quality_inspector"], initial, null);
        var duplicate = await Assert.ThrowsAsync<HttpRequestException>(() => manager.AddStaffAsync("kalite.yeni", [], initial, null));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Bu personel kodu zaten kullanılıyor.", duplicate.Message);
        var self = await Assert.ThrowsAsync<HttpRequestException>(() => manager.SetStaffActiveAsync("e3-manager-1-1", false));
        Assert.Equal("Kendi üyeliğinizi pasifleştiremezsiniz.", self.Message);
        await manager.SetStaffRolesAsync("kalite.yeni", ["quality_inspector", "acceptance_auditor"]);
        await manager.SetStaffActiveAsync("kalite.yeni", false);
        var row = Assert.Single((await manager.ReadStaffAsync()).Staff, member => member.StaffId == "kalite.yeni");
        Assert.False(row.Active);
        Assert.Equal(["acceptance_auditor", "quality_inspector"], row.Roles);
        await manager.SetStaffActiveAsync("kalite.yeni", true);
        var reset = NewPassword();
        await manager.ResetStaffPasswordAsync("kalite.yeni", reset);

        using var newcomer = Assert.IsType<CentralIntakeClient>(await CentralIntakeClient.SignInAsync(endpoint, 1, 1, "kalite.yeni", reset));
        var wrong = await Assert.ThrowsAsync<HttpRequestException>(() => newcomer.ChangeOwnPasswordAsync("yanlis-" + reset, NewPassword()));
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        var own = NewPassword();
        await newcomer.ChangeOwnPasswordAsync(reset, own);
        var denied = await Assert.ThrowsAsync<HttpRequestException>(() => newcomer.ReadStaffAsync());
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Null(await CentralIntakeClient.SignInAsync(endpoint, 1, 1, "kalite.yeni", reset));
        Assert.NotNull(await CentralIntakeClient.SignInAsync(endpoint, 1, 1, "kalite.yeni", own));
    }

    private static string NewPassword() => "Sentetik-" + Guid.NewGuid().ToString("N");

    private static HttpClient Bearer(Uri endpoint, string token)
    {
        var http = new HttpClient { BaseAddress = endpoint };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static Task<HttpResponseMessage> SignInRawAsync(HttpClient http, string staffId, string password) =>
        http.PostAsJsonAsync(SessionsPath, new { companyId = 1, branchId = 1, staffId, password });

    private static async Task<string> SignInAsync(HttpClient http, string staffId, string password)
    {
        using var response = await SignInRawAsync(http, staffId, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }
}
