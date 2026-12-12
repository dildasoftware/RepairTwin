using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.Application;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlWorkshopTechnicianTests
{
    private const string FirstBranch = "/api/companies/1/branches/1/workshop/technicians";
    private const string SecondBranch = "/api/companies/1/branches/2/workshop/technicians";

    [PostgreSqlFact]
    public async Task AssignmentCandidatesFollowBranchAndLiveMembershipAfterUpgrade()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        await database.InstallThroughAsync(7);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.service_requests
                (company_id, branch_id, device_id, received_by_staff_id, fault_description, received_at)
            VALUES (1, 1, 1, 'e1-staff-1-1', 'Önceki sentetik kabul', now());
            """);
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = Assert.Single(server.Urls);
        using var first = Client(endpoint, logins, "e1-staff-1-1");
        using var second = Client(endpoint, logins, "e1-staff-1-2");
        using var auditor = Client(endpoint, logins, "e1-auditor-1-1");
        using var technician = Client(endpoint, logins, "e2-technician-1-1");

        var firstCandidate = Assert.Single((await first.GetFromJsonAsync<WorkshopTechnician[]>(FirstBranch))!);
        var secondCandidate = Assert.Single((await second.GetFromJsonAsync<WorkshopTechnician[]>(SecondBranch))!);
        Assert.NotEqual(firstCandidate.Id, secondCandidate.Id);
        Assert.Equal("Sentetik Teknisyen 1", firstCandidate.Name);
        Assert.Equal("Sentetik Teknisyen 2", secondCandidate.Name);
        using var historical = await first.GetAsync("/api/companies/1/branches/1/service-requests/RT-000001");
        Assert.Equal(HttpStatusCode.OK, historical.StatusCode);
        await AssertStatusAsync(first, SecondBranch, HttpStatusCode.Forbidden);
        await AssertStatusAsync(auditor, FirstBranch, HttpStatusCode.Forbidden);
        await AssertStatusAsync(technician, FirstBranch, HttpStatusCode.Forbidden);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.staff_memberships SET active = false
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e2-technician-1-1';
            """);
        Assert.Empty((await first.GetFromJsonAsync<WorkshopTechnician[]>(FirstBranch))!);
        Assert.Equal(secondCandidate, Assert.Single((await second.GetFromJsonAsync<WorkshopTechnician[]>(SecondBranch))!));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions WHERE permission_code = 'work_order.plan';
            """);
        await AssertStatusAsync(first, FirstBranch, HttpStatusCode.Forbidden);
    }

    [PostgreSqlFact]
    public async Task DatabaseRejectsANonMemberOrDuplicateTechnicianInABranch()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;

        var wrongBranch = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.branch_technicians (company_id, branch_id, staff_id, display_name)
            VALUES (1, 1, 'e2-technician-1-2', 'Yanlış şube');
            """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongBranch.SqlState);
        Assert.Equal("technician_staff_scope", wrongBranch.ConstraintName);

        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.branch_technicians (company_id, branch_id, staff_id, display_name)
            VALUES (1, 1, 'e2-technician-1-1', 'İkinci tanım');
            """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
    }

    [Fact]
    public async Task TheExistingSqliteDemoHasNoWorkshopTechnicianEndpoint()
    {
        var (app, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var server = app;
        await server.StartAsync();
        using var client = Client(Assert.Single(server.Urls), logins, "e1-staff-1-1");
        await AssertStatusAsync(client, FirstBranch, HttpStatusCode.NotFound);
    }

    private static HttpClient Client(string endpoint, IReadOnlyList<DemoBranchLogin> logins, string staffId) => new()
    {
        BaseAddress = new Uri(endpoint),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", logins.Single(item => item.StaffId == staffId).Token) }
    };

    private static async Task AssertStatusAsync(HttpClient client, string path, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
    }
}
