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

public sealed class PostgreSqlServiceQualityTests
{
    private const string Path = "/api/companies/1/branches/1/service-requests/RT-000001/quality";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<QualityTestKind>(allowIntegerValues: false) }
    };

    [PostgreSqlFact]
    public async Task ASeparateInspectorRecordsOneQualityDecisionForTheCurrentRepair()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        var assigned = Login(logins, "e2-technician-1-1");
        using var dispatcher = Client(endpoint, planner);
        using var repairer = Client(endpoint, assigned);
        using var plannerHttp = Http(endpoint, planner);
        using var repairHttp = Http(endpoint, assigned);
        using var qa = Http(endpoint, Login(logins, "e1-auditor-1-1"));
        using var outside = Http(endpoint, Login(logins, "e1-auditor-1-2"));
        var tracking = await PrepareRepairAsync(dispatcher, planner.DeviceId);
        await AssertStatusAsync(qa.GetAsync(Path), HttpStatusCode.Conflict);
        await repairer.CompleteRepairAsync(await repairer.FindAsync(tracking), "Sentetik onarım tamamlandı.");
        var initial = await qa.GetFromJsonAsync<CentralQualityCheck>(Path, Json);
        Assert.NotNull(initial);
        Assert.True(initial.CanRecord);
        Assert.Null(initial.Result);
        Assert.Equal(3, initial.Checklist.Count);
        var planningView = await plannerHttp.GetFromJsonAsync<CentralQualityCheck>(Path, Json);
        Assert.False(planningView!.CanRecord);

        var pass = Decision(initial.RepairVersion, true, null);
        Assert.Equal(HttpStatusCode.BadRequest, await SubmitAsync(qa, Decision(initial.RepairVersion, false, null)));
        Assert.Equal(HttpStatusCode.BadRequest, await SubmitAsync(qa, pass with { Results = [null!, null!, null!] }));
        Assert.Equal(HttpStatusCode.Conflict, await SubmitAsync(qa, pass with { RepairVersion = initial.RepairVersion - 1 }));
        Assert.Equal(HttpStatusCode.Forbidden, await SubmitAsync(plannerHttp, pass));
        Assert.Equal(HttpStatusCode.Forbidden, await SubmitAsync(outside, pass));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e2-technician-1-1', 'quality_inspector');
            """);
        Assert.False((await repairHttp.GetFromJsonAsync<CentralQualityCheck>(Path, Json))!.CanRecord);
        Assert.Equal(HttpStatusCode.Forbidden, await SubmitAsync(repairHttp, pass));
        Assert.Equal((0L, 0L), await CountsAsync(database));

        var failed = Decision(initial.RepairVersion, false, "Sentetik kalite bulgusu");
        var outcomes = await Task.WhenAll(SubmitAsync(qa, pass), SubmitAsync(qa, failed));
        Assert.Single(outcomes, status => status == HttpStatusCode.NoContent);
        Assert.Single(outcomes, status => status == HttpStatusCode.Conflict);
        var final = await plannerHttp.GetFromJsonAsync<CentralQualityCheck>(Path, Json);
        Assert.NotNull(final?.Result);
        Assert.False(final.CanRecord);
        Assert.Equal("e1-auditor-1-1", final.Result.CheckedBy);
        Assert.Equal(final.Result.Passed, final.Result.Items.All(item => item.Passed));
        Assert.Equal(initial.Checklist.Select(test => (test.Kind, test.Label)), final.Result.Items.Select(item => (item.Kind, item.Label)));
        Assert.Equal(final.Result.Passed ? null : failed.Note, final.Result.Note);
        Assert.Equal((1L, 3L), await CountsAsync(database));
    }

    [PostgreSqlFact]
    public async Task QualityDecisionAndItemsRollBackTogetherOnItemFailure()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        using var dispatcher = Client(endpoint, planner);
        using var repairer = Client(endpoint, Login(logins, "e2-technician-1-1"));
        using var qa = Http(endpoint, Login(logins, "e1-auditor-1-1"));
        var tracking = await PrepareRepairAsync(dispatcher, planner.DeviceId);
        await repairer.CompleteRepairAsync(await repairer.FindAsync(tracking), "Sentetik kalite hata provası");
        var view = await qa.GetFromJsonAsync<CentralQualityCheck>(Path, Json);
        Assert.NotNull(view);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_test_item() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.kind = 2 THEN RAISE EXCEPTION 'Synthetic quality item rejection'; END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER reject_test_item BEFORE INSERT ON repairtwin_e1.service_quality_check_items
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_test_item();
            """);
        Assert.Equal(HttpStatusCode.InternalServerError, await SubmitAsync(qa, Decision(view.RepairVersion, false, "Sentetik bulgu")));
        Assert.Equal((0L, 0L), await CountsAsync(database));
        var after = await qa.GetFromJsonAsync<CentralQualityCheck>(Path, Json);
        Assert.Null(after!.Result);
        Assert.True(after.CanRecord);
    }

    private static RecordCentralQualityCheck Decision(int version, bool pass, string? note) =>
        new(version, QualityChecklist.For(null).Select(test => new QualityTestInput(test.Kind, pass || test.Kind != QualityTestKind.ReportedFault)).ToArray(), note);

    private static async Task<string> PrepareRepairAsync(CentralIntakeClient client, int deviceId)
    {
        var tracking = await client.SubmitAcceptanceAsync(client.PrepareAcceptance(deviceId, "Sentetik kalite kabulü"));
        var candidate = Assert.Single(await client.ListWorkshopTechniciansAsync());
        await client.AssignWorkOrderAsync(tracking, new AssignWorkOrder(candidate.Id, WorkPriority.Normal), await client.ReadWorkOrderAsync(tracking));
        await client.StartInspectionAsync(await client.FindAsync(tracking));
        return tracking;
    }

    private static async Task<HttpStatusCode> SubmitAsync(HttpClient client, RecordCentralQualityCheck check)
    {
        using var response = await client.PostAsJsonAsync(Path, check, Json);
        return response.StatusCode;
    }

    private static async Task AssertStatusAsync(Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<(long, long)> CountsAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var query = source.CreateCommand("""
            SELECT (SELECT count(*) FROM repairtwin_e1.service_quality_checks),
                   (SELECT count(*) FROM repairtwin_e1.service_quality_check_items)
            """);
        await using var row = await query.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        return (row.GetInt64(0), row.GetInt64(1));
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient Client(Uri endpoint, DemoBranchLogin login) => new(endpoint, login.CompanyId, login.BranchId, login.Token);

    private static HttpClient Http(Uri endpoint, DemoBranchLogin login) => new()
    {
        BaseAddress = endpoint, DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
