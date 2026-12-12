using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlServiceRepairTests
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests/";

    [PostgreSqlFact]
    public async Task OnlyTheAssignedTechnicianCompletesAnInspectedRepairOnce()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        var technician = Login(logins, "e2-technician-1-1");
        var outside = Login(logins, "e2-technician-1-2");
        var sameBranch = Login(logins, "e1-auditor-1-1");
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e1-auditor-1-1', 'repair_technician');
            """);
        using var dispatch = Client(endpoint, planner);
        using var actorHttp = Http(endpoint, technician);
        using var plannerHttp = Http(endpoint, planner);
        using var outsideHttp = Http(endpoint, outside);
        using var colleagueHttp = Http(endpoint, sameBranch);
        var original = dispatch.PrepareAcceptance(planner.DeviceId, "Sentetik onarım kabulü");
        var tracking = await dispatch.SubmitAcceptanceAsync(original);
        var candidate = Assert.Single(await dispatch.ListWorkshopTechniciansAsync());
        var assignment = await dispatch.AssignWorkOrderAsync(tracking, new AssignWorkOrder(candidate.Id, WorkPriority.High),
            await dispatch.ReadWorkOrderAsync(tracking));
        var received = await dispatch.FindAsync(tracking);

        Assert.Equal(HttpStatusCode.Conflict, await CompleteAsync(actorHttp, tracking, received.VersionTag, "Erken deneme"));
        Assert.Equal(HttpStatusCode.Forbidden, await CompleteAsync(colleagueHttp, tracking, received.VersionTag, "Atanmamış personel"));
        Assert.Equal(HttpStatusCode.Forbidden, await CompleteAsync(plannerHttp, tracking, received.VersionTag, "Planlama yetkisi"));
        Assert.Equal(HttpStatusCode.Forbidden, await CompleteAsync(outsideHttp, tracking, received.VersionTag, "Başka şube"));
        Assert.Empty(await RepairsAsync(database));

        await dispatch.StartInspectionAsync(received);
        var inspection = await dispatch.FindAsync(tracking);
        Assert.Equal((HttpStatusCode)428, await CompleteAsync(actorHttp, tracking, null, "Sürümsüz deneme"));
        Assert.Equal(HttpStatusCode.BadRequest, await CompleteAsync(actorHttp, tracking, inspection.VersionTag, " "));
        Assert.Equal(HttpStatusCode.PreconditionFailed, await CompleteAsync(actorHttp, tracking, received.VersionTag, "Eski sürüm"));
        var attempts = await Task.WhenAll(CompleteAsync(actorHttp, tracking, inspection.VersionTag, "  Parça bağlantısı yenilendi.  "),
            CompleteAsync(actorHttp, tracking, inspection.VersionTag, "Kablo bağlantısı onarıldı."));
        Assert.Single(attempts, code => code == HttpStatusCode.NoContent);
        Assert.Single(attempts, code => code == HttpStatusCode.PreconditionFailed);

        var finished = await dispatch.FindAsync(tracking);
        Assert.Equal(ServiceStatus.Repaired, finished.Status);
        Assert.Equal("\"rt-1-v3\"", finished.VersionTag?.Tag);
        Assert.Equal(new[] { ServiceStatus.Received, ServiceStatus.UnderInspection, ServiceStatus.Repaired }, finished.History.Select(entry => entry.Status));
        var saved = Assert.Single(await RepairsAsync(database));
        Assert.Equal((3, assignment.Order!.Revision, technician.StaffId, finished.History[^1].RepairNote),
            (saved.Version, saved.Assignment, saved.Staff, saved.Note));
        Assert.Contains(saved.Note, new[] { "Parça bağlantısı yenilendi.", "Kablo bağlantısı onarıldı." });
        Assert.Equal(HttpStatusCode.Conflict, await CompleteAsync(actorHttp, tracking, finished.VersionTag, "İkinci onarım"));
        var blocked = await Assert.ThrowsAsync<HttpRequestException>(() => dispatch.AssignWorkOrderAsync(tracking,
            new AssignWorkOrder(candidate.Id, WorkPriority.Urgent), assignment));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(tracking, await dispatch.SubmitAcceptanceAsync(original));
        using var assigned = Client(endpoint, technician);
        Assert.Equal(ServiceStatus.Repaired, Assert.Single((await assigned.ReadAssignedQueueAsync()).Items).Status);
    }

    [PostgreSqlFact]
    public async Task FailedRepairEventRollsBackTheVersionChange()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        using var dispatch = Client(endpoint, planner);
        using var actor = Http(endpoint, Login(logins, "e2-technician-1-1"));
        var tracking = await dispatch.SubmitAcceptanceAsync(dispatch.PrepareAcceptance(planner.DeviceId, "Sentetik geri alma"));
        var candidate = Assert.Single(await dispatch.ListWorkshopTechniciansAsync());
        await dispatch.AssignWorkOrderAsync(tracking, new AssignWorkOrder(candidate.Id, WorkPriority.Normal), await dispatch.ReadWorkOrderAsync(tracking));
        await dispatch.StartInspectionAsync(await dispatch.FindAsync(tracking));
        var initial = await dispatch.FindAsync(tracking);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_repair_event() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Synthetic repair event failure';
            END; $$;
            CREATE TRIGGER reject_repair_event BEFORE INSERT ON repairtwin_e1.service_request_repairs
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_repair_event();
            """);
        Assert.Equal(HttpStatusCode.InternalServerError, await CompleteAsync(actor, tracking, initial.VersionTag, "Geri alınan işlem"));
        var current = await dispatch.FindAsync(tracking);
        Assert.Equal(initial.VersionTag, current.VersionTag);
        Assert.Equal(ServiceStatus.UnderInspection, current.Status);
        Assert.Equal(2, current.History.Count);
        Assert.Empty(await RepairsAsync(database));
    }

    private static async Task<HttpStatusCode> CompleteAsync(HttpClient client, string tracking, EntityTagHeaderValue? tag, string note)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, BranchOne + tracking)
        {
            Content = JsonContent.Create(new { status = "Repaired", repairNote = note })
        };
        if (tag is not null)
        {
            request.Headers.IfMatch.Add(tag);
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task<List<(int Version, int Assignment, string Staff, string Note)>> RepairsAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT request_version, work_order_revision, completed_by, repair_note FROM repairtwin_e1.service_request_repairs
            """);
        await using var rows = await command.ExecuteReaderAsync();
        var result = new List<(int, int, string, string)>();
        while (await rows.ReadAsync())
        {
            result.Add((rows.GetInt32(0), rows.GetInt32(1), rows.GetString(2), rows.GetString(3)));
        }
        return result;
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient Client(Uri endpoint, DemoBranchLogin login) => new(endpoint, login.CompanyId, login.BranchId, login.Token);

    private static HttpClient Http(Uri endpoint, DemoBranchLogin login) => new()
    {
        BaseAddress = endpoint, DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
