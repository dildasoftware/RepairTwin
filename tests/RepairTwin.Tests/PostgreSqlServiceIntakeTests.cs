using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlServiceIntakeTests
{
    private const string BranchTwo = "/api/companies/1/branches/2/service-requests";

    [PostgreSqlFact]
    public async Task IntakeSurvivesApiRestartAndRevokingMembershipBlocksTheCurrentSession()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (firstApp, firstLogins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        Uri location;
        await using (firstApp)
        {
            await firstApp.StartAsync();
            var login = firstLogins.Single(login => login.StaffId == "e1-staff-1-2");
            using var staff = Client(Assert.Single(firstApp.Urls), login.Token);
            using var created = await staff.PostAsJsonAsync(BranchTwo, new
            {
                deviceId = login.DeviceId,
                faultDescription = "  Ekran açılmıyor  ",
                condition = new { appearance = "VisibleDamage", accessories = "Adaptör", note = "Kasada çatlak" }
            });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            location = Assert.IsType<Uri>(created.Headers.Location);
            await firstApp.StopAsync();
        }

        var (reopened, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var restarted = reopened;
        await restarted.StartAsync();
        var restartedLogin = logins.Single(login => login.StaffId == "e1-staff-1-2");
        using var restartedStaff = Client(Assert.Single(restarted.Urls), restartedLogin.Token);
        using var found = await restartedStaff.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var body = await found.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Ekran açılmıyor", body.GetProperty("faultDescription").GetString());
        Assert.Equal("VisibleDamage", body.GetProperty("condition").GetProperty("appearance").GetString());
        Assert.Equal("Adaptör", body.GetProperty("condition").GetProperty("accessories").GetString());
        Assert.Equal("Kasada çatlak", body.GetProperty("condition").GetProperty("note").GetString());
        var firstStatus = Assert.Single(body.GetProperty("history").EnumerateArray());
        Assert.Equal("Received", firstStatus.GetProperty("status").GetString());
        Assert.Equal(body.GetProperty("receivedAt").GetDateTimeOffset(), firstStatus.GetProperty("changedAt").GetDateTimeOffset());

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.staff_memberships SET active = false
            WHERE company_id = 1 AND branch_id = 2 AND staff_id = 'e1-staff-1-2'
            """);
        using var forbiddenRead = await restartedStaff.GetAsync(location);
        using var forbiddenWrite = await restartedStaff.PostAsJsonAsync(BranchTwo,
            new { deviceId = restartedLogin.DeviceId, faultDescription = "Açılmıyor" });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenWrite.StatusCode);

        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var stored = source.CreateCommand("""
            SELECT count(*) FROM repairtwin_e1.service_requests
            WHERE company_id = 1 AND branch_id = 2 AND received_by_staff_id = 'e1-staff-1-2'
            """);
        Assert.Equal(1L, await stored.ExecuteScalarAsync());
    }

    [PostgreSqlFact]
    public async Task DatabaseRejectsCrossScopeDeviceStaffAndBranchReferences()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (application, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = application;
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString,
            "INSERT INTO repairtwin_e1.companies VALUES (99, 'E1 unrelated company')");

        var wrongDevice = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.service_requests
                (company_id, branch_id, device_id, received_by_staff_id, fault_description, received_at)
            VALUES (1, 1, 2, 'e1-staff-1-1', 'E1 demo', now())
            """));
        var wrongStaff = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.service_requests
                (company_id, branch_id, device_id, received_by_staff_id, fault_description, received_at)
            VALUES (1, 1, 1, 'e1-staff-1-2', 'E1 demo', now())
            """));
        var wrongCompany = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id)
            VALUES (99, 1, 'e1-staff-1-1')
            """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongDevice.SqlState);
        Assert.Equal("service_request_device_scope", wrongDevice.ConstraintName);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongStaff.SqlState);
        Assert.Equal("service_request_staff_membership", wrongStaff.ConstraintName);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongCompany.SqlState);
        Assert.Equal("staff_membership_branch", wrongCompany.ConstraintName);
    }

    private static HttpClient Client(string address, string token) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
    };
}
