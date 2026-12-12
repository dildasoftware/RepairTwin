using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlWorkOrderPlanTests
{
    private const string FirstBranch = "/api/companies/1/branches/1";
    private const string SecondBranch = "/api/companies/1/branches/2";
    private const string FirstPlan = FirstBranch + "/service-requests/RT-000001/work-order";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<WorkPriority>(allowIntegerValues: false) }
    };

    [PostgreSqlFact]
    public async Task ConcurrentCreationAndRevisionWriteOneEventEachAndRejectStaleOrOutOfScopeChanges()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e1-auditor-1-1', 'intake_operator');
            """);
        var endpoint = Assert.Single(server.Urls);
        using var first = Client(endpoint, logins, "e1-staff-1-1");
        using var colleague = Client(endpoint, logins, "e1-auditor-1-1");
        using var outside = Client(endpoint, logins, "e1-staff-1-2");
        using var technician = Client(endpoint, logins, "e2-technician-1-1");
        await AcceptAsync(first);
        var candidate = await CandidateAsync(first, FirstBranch);
        var otherBranchCandidate = await CandidateAsync(outside, SecondBranch);
        Assert.Equal(HttpStatusCode.NoContent, (await GetAsync(first, FirstPlan)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(outside, FirstPlan.Replace(FirstBranch, SecondBranch))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(technician, FirstPlan)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(outside, candidate, WorkPriority.Normal, createOnly: true)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await PutAsync(first, otherBranchCandidate, WorkPriority.Normal, createOnly: true)).Status);
        Assert.Equal((HttpStatusCode)428, (await PutAsync(first, candidate, WorkPriority.Normal)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(first, candidate, WorkPriority.Normal, etag: "W/\"wo-1-v1\"")).Status);
        Assert.Empty(await RevisionsAsync(database));

        var creations = await Task.WhenAll(PutAsync(first, candidate, WorkPriority.High, createOnly: true),
            PutAsync(colleague, candidate, WorkPriority.Urgent, createOnly: true));
        var created = Assert.Single(creations, result => result.Status == HttpStatusCode.Created);
        Assert.Single(creations, result => result.Status == HttpStatusCode.PreconditionFailed);
        Assert.Equal(FirstPlan, created.Location);
        Assert.Equal("\"wo-1-v1\"", created.Tag);
        Assert.Equal(created.Order, (await GetAsync(first, FirstPlan)).Order);

        var updates = await Task.WhenAll(PutAsync(first, candidate, WorkPriority.Normal, etag: created.Tag),
            PutAsync(colleague, candidate, WorkPriority.High, etag: created.Tag));
        var updated = Assert.Single(updates, result => result.Status == HttpStatusCode.OK);
        Assert.Single(updates, result => result.Status == HttpStatusCode.PreconditionFailed);
        Assert.Equal("\"wo-1-v2\"", updated.Tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PutAsync(first, candidate, WorkPriority.High, etag: "\"wo-2-v2\"")).Status);
        Assert.Equal(updated.Order, (await GetAsync(first, FirstPlan)).Order);
        Assert.Equal(new[] { 1, 2 }, await RevisionsAsync(database));
        using var intake = await first.GetAsync(FirstBranch + "/service-requests/RT-000001");
        Assert.Equal("\"rt-1-v1\"", intake.Headers.ETag?.Tag);
    }

    [PostgreSqlFact]
    public async Task FailedAuditAndInactiveCandidateLeaveThePreviousPlanIntact()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        using var first = Client(Assert.Single(server.Urls), logins, "e1-staff-1-1");
        await AcceptAsync(first);
        var candidate = await CandidateAsync(first, FirstBranch);
        var created = await PutAsync(first, candidate, WorkPriority.Normal, createOnly: true);
        Assert.Equal(HttpStatusCode.Created, created.Status);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_demo_plan_event() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Synthetic work order audit failure';
            END; $$;
            CREATE TRIGGER reject_demo_plan_event BEFORE INSERT ON repairtwin_e1.work_order_assignment_events
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_demo_plan_event();
            """);
        Assert.Equal(HttpStatusCode.InternalServerError, (await PutAsync(first, candidate, WorkPriority.Urgent, etag: created.Tag)).Status);
        Assert.Equal(created.Order, (await GetAsync(first, FirstPlan)).Order);
        Assert.Equal(new[] { 1 }, await RevisionsAsync(database));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DROP TRIGGER reject_demo_plan_event ON repairtwin_e1.work_order_assignment_events;
            UPDATE repairtwin_e1.staff_memberships SET active = false
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e2-technician-1-1';
            UPDATE repairtwin_e1.branch_technicians SET display_name = 'Güncel ad'
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e2-technician-1-1';
            """);
        Assert.Equal(HttpStatusCode.Conflict, (await PutAsync(first, candidate, WorkPriority.High, etag: created.Tag)).Status);
        var unchanged = await GetAsync(first, FirstPlan);
        Assert.Equal(created.Order, unchanged.Order);
        Assert.Equal(created.Tag, unchanged.Tag);
        Assert.Equal(new[] { 1 }, await RevisionsAsync(database));
    }

    [PostgreSqlFact]
    public async Task HistoryUsesItsOwnPermissionAndPagesStableAuditEvents()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = Assert.Single(server.Urls);
        using var first = Client(endpoint, logins, "e1-staff-1-1");
        using var auditor = Client(endpoint, logins, "e1-auditor-1-1");
        using var outside = Client(endpoint, logins, "e1-staff-1-2");
        await AcceptAsync(first);
        var candidate = await CandidateAsync(first, FirstBranch);
        var empty = await first.GetFromJsonAsync<WorkOrderHistoryPage>(FirstPlan + "/history", Json);
        Assert.NotNull(empty);
        Assert.Empty(empty.Entries);
        await AssertHistoryStatusAsync(auditor, FirstPlan + "/history", HttpStatusCode.Forbidden);
        await AssertHistoryStatusAsync(outside, FirstPlan + "/history", HttpStatusCode.Forbidden);
        await AssertHistoryStatusAsync(outside, FirstPlan.Replace(FirstBranch, SecondBranch) + "/history", HttpStatusCode.NotFound);
        await AssertHistoryStatusAsync(first, FirstPlan + "/history?limit=51", HttpStatusCode.BadRequest);
        await AssertHistoryStatusAsync(first, FirstPlan + "/history?beforeRevision=0", HttpStatusCode.BadRequest);

        var created = await PutAsync(first, candidate, WorkPriority.Normal, createOnly: true);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var updated = await PutAsync(first, candidate, WorkPriority.High, etag: created.Tag);
        Assert.Equal(HttpStatusCode.OK, updated.Status);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('acceptance_auditor', 'work_order.history.read');
            DELETE FROM repairtwin_e1.branch_role_permissions
            WHERE role_code = 'intake_operator' AND permission_code = 'work_order.history.read';
            """);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(auditor, FirstPlan)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(auditor, candidate, WorkPriority.Urgent, etag: updated.Tag)).Status);
        await AssertHistoryStatusAsync(first, FirstPlan + "/history", HttpStatusCode.Forbidden);
        var newest = await auditor.GetFromJsonAsync<WorkOrderHistoryPage>(FirstPlan + "/history?limit=1", Json);
        Assert.NotNull(newest);
        var saved = Assert.Single(newest.Entries);
        Assert.Equal((2, candidate, "Sentetik Teknisyen 1", WorkPriority.High, "e1-staff-1-1"),
            (saved.Revision, saved.TechnicianId, saved.TechnicianName, saved.Priority, saved.StaffId));
        Assert.Equal(updated.Order!.UpdatedAt, saved.OccurredAt);
        Assert.Equal(2, newest.BeforeRevision);

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(first, candidate, WorkPriority.Urgent, etag: updated.Tag)).Status);
        var older = await auditor.GetFromJsonAsync<WorkOrderHistoryPage>($"{FirstPlan}/history?limit=1&beforeRevision={newest.BeforeRevision}", Json);
        Assert.NotNull(older);
        Assert.Equal(1, Assert.Single(older.Entries).Revision);
        Assert.Null(older.BeforeRevision);
    }

    private static async Task AssertHistoryStatusAsync(HttpClient client, string path, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task AcceptAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync(FirstBranch + "/service-requests",
            new { deviceId = 1, faultDescription = "Sentetik iş emri kabulü" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<int> CandidateAsync(HttpClient client, string branch) =>
        Assert.Single((await client.GetFromJsonAsync<WorkshopTechnician[]>(branch + "/workshop/technicians"))!).Id;

    private static async Task<PlanResponse> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        return await ReadAsync(response);
    }

    private static async Task<PlanResponse> PutAsync(HttpClient client, int technicianId, WorkPriority priority,
        bool createOnly = false, string? etag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, FirstPlan)
        {
            Content = JsonContent.Create(new AssignWorkOrder(technicianId, priority), options: Json)
        };
        if (createOnly)
        {
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        }
        if (etag is not null)
        {
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(etag));
        }

        using var response = await client.SendAsync(request);
        return await ReadAsync(response);
    }

    private static async Task<PlanResponse> ReadAsync(HttpResponseMessage response) => new(response.StatusCode, response.Headers.ETag?.Tag,
        response.Headers.Location?.OriginalString, response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK
            ? await response.Content.ReadFromJsonAsync<CentralWorkOrder>(Json) : null);

    private static async Task<int[]> RevisionsAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("SELECT revision FROM repairtwin_e1.work_order_assignment_events ORDER BY revision");
        await using var rows = await command.ExecuteReaderAsync();
        var revisions = new List<int>();
        while (await rows.ReadAsync())
        {
            revisions.Add(rows.GetInt32(0));
        }
        return revisions.ToArray();
    }

    private static HttpClient Client(string endpoint, IReadOnlyList<DemoBranchLogin> logins, string staffId) => new()
    {
        BaseAddress = new Uri(endpoint),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", logins.Single(item => item.StaffId == staffId).Token) }
    };

    private sealed record PlanResponse(HttpStatusCode Status, string? Tag, string? Location, CentralWorkOrder? Order);
}
