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

public sealed class PostgreSqlReworkTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<QualityTestKind>(allowIntegerValues: false) }
    };

    [PostgreSqlFact]
    public async Task FailedQualityReturnsOnceAndPreservesTheFirstAttemptWhenASecondRepairIsDelivered()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var origin = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        var technician = Login(logins, "e2-technician-1-1");
        using var desk = Client(origin, planner);
        using var repairer = Client(origin, technician);
        using var qa = Client(origin, Login(logins, "e1-auditor-1-1"));
        using var deskHttp = RawClient(origin, planner);
        using var repairHttp = RawClient(origin, technician);
        using var outside = RawClient(origin, Login(logins, "e1-auditor-1-2"));
        var tracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(planner.DeviceId, "Sentetik yeniden onarım kabulü"));
        var historyPath = $"/api/companies/1/branches/1/service-requests/{tracking}/quality/history";
        Assert.Empty((await desk.ReadQualityHistoryAsync(tracking)).Entries);
        var technicianId = Assert.Single(await desk.ListWorkshopTechniciansAsync()).Id;
        var initialPlan = await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(technicianId, WorkPriority.High),
            await desk.ReadWorkOrderAsync(tracking));
        await desk.StartInspectionAsync(await desk.FindAsync(tracking));
        await repairer.CompleteRepairAsync(await repairer.FindAsync(tracking), "İlk sentetik onarım");
        var firstRepair = await desk.FindAsync(tracking);
        Assert.Equal(HttpStatusCode.Conflict, await ReturnAsync(deskHttp, firstRepair));
        var initialQuality = await DecideAsync(qa, tracking, false);
        Assert.Equal(HttpStatusCode.Forbidden, await ReturnAsync(repairHttp, firstRepair));

        var concurrent = await Task.WhenAll(ReturnAsync(deskHttp, firstRepair), ReturnAsync(deskHttp, firstRepair));
        Assert.Single(concurrent, status => status == HttpStatusCode.NoContent);
        Assert.Single(concurrent, status => status == HttpStatusCode.PreconditionFailed);
        var reopened = await desk.FindAsync(tracking);
        Assert.Equal(ServiceStatus.Rework, reopened.Status);
        Assert.Equal("\"rt-1-v4\"", reopened.VersionTag?.Tag);
        Assert.Equal(HttpStatusCode.Conflict, await ReturnAsync(deskHttp, reopened));
        Assert.Equal(ServiceStatus.Rework, Assert.Single((await repairer.ReadAssignedQueueAsync()).Items).Status);

        var nextPlan = await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(technicianId, WorkPriority.Urgent), initialPlan);
        Assert.Equal(2, nextPlan.Order!.Revision);
        await repairer.CompleteRepairAsync(await repairer.FindAsync(tracking), "İkinci sentetik onarım");
        var secondRepair = await desk.FindAsync(tracking);
        Assert.Equal("\"rt-1-v5\"", secondRepair.VersionTag?.Tag);
        var pending = await qa.ReadQualityAsync(tracking);
        Assert.Equal(5, pending.RepairVersion);
        Assert.Null(pending.Result);
        var earlier = Assert.Single((await desk.ReadQualityHistoryAsync(tracking)).Entries);
        Assert.Equal(3, earlier.RepairVersion);
        Assert.False(earlier.Result.Passed);
        var outdated = await Assert.ThrowsAsync<HttpRequestException>(() => qa.RecordQualityAsync(tracking, initialQuality));
        Assert.Equal(HttpStatusCode.Conflict, outdated.StatusCode);
        await DecideAsync(qa, tracking, true);
        Assert.Equal(HttpStatusCode.Conflict, await ReturnAsync(deskHttp, secondRepair));
        await desk.DeliverAsync(secondRepair);

        var delivered = await desk.FindAsync(tracking);
        Assert.Equal("\"rt-1-v6\"", delivered.VersionTag?.Tag);
        Assert.Equal(new[] { ServiceStatus.Received, ServiceStatus.UnderInspection, ServiceStatus.Repaired, ServiceStatus.Rework,
            ServiceStatus.Repaired, ServiceStatus.Delivered }, delivered.History.Select(item => item.Status));
        Assert.Equal(new[] { "İlk sentetik onarım", "İkinci sentetik onarım" }, delivered.History
            .Where(item => item.Status == ServiceStatus.Repaired).Select(item => item.RepairNote));

        using var firstPage = await deskHttp.GetAsync($"{historyPath}?limit=1");
        firstPage.EnsureSuccessStatusCode();
        Assert.True(firstPage.Headers.CacheControl?.NoStore);
        var newest = await firstPage.Content.ReadFromJsonAsync<CentralQualityHistoryPage>(Json);
        Assert.NotNull(newest);
        Assert.Equal(5, newest.BeforeRepairVersion);
        var approved = Assert.Single(newest.Entries);
        Assert.Equal(5, approved.RepairVersion);
        Assert.True(approved.Result.Passed);
        Assert.Equal(3, approved.Result.Items.Count);
        Assert.Equal("e1-auditor-1-1", approved.Result.CheckedBy);
        var priorPage = await desk.ReadQualityHistoryAsync(tracking, newest.BeforeRepairVersion);
        Assert.Null(priorPage.BeforeRepairVersion);
        var prior = Assert.Single(priorPage.Entries);
        Assert.Equal(3, prior.RepairVersion);
        Assert.Equal("İlk sentetik kalite bulgusu", prior.Result.Note);
        Assert.Equal(3, prior.Result.Items.Count);
        Assert.Single(prior.Result.Items, item => !item.Passed && item.Kind == QualityTestKind.ReportedFault);
        Assert.Equal(new[] { 5, 3 }, (await desk.ReadQualityHistoryAsync(tracking)).Entries.Select(item => item.RepairVersion));
        Assert.Empty((await desk.ReadQualityHistoryAsync(tracking, 3)).Entries);
        await AssertStatusAsync(deskHttp, $"{historyPath}?limit=51", HttpStatusCode.BadRequest);
        await AssertStatusAsync(deskHttp, $"{historyPath}?beforeRepairVersion=0", HttpStatusCode.BadRequest);
        await AssertStatusAsync(deskHttp, historyPath.Replace("/companies/1/", "/companies/2/"), HttpStatusCode.Forbidden);
        await AssertStatusAsync(outside, historyPath, HttpStatusCode.Forbidden);
        await AssertStatusAsync(outside, historyPath.Replace("/branches/1/", "/branches/2/"), HttpStatusCode.NotFound);
        await AssertStatusAsync(repairHttp, historyPath, HttpStatusCode.Forbidden);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.staff_membership_roles
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e1-staff-1-1' AND role_code = 'intake_operator'
            """);
        await AssertStatusAsync(deskHttp, historyPath, HttpStatusCode.Forbidden);

        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var query = source.CreateCommand("""
            SELECT q.repair_version, q.passed, q.note, p.work_order_revision
            FROM repairtwin_e1.service_quality_checks q JOIN repairtwin_e1.service_request_repairs p
                ON q.company_id = p.company_id AND q.branch_id = p.branch_id AND q.request_id = p.request_id AND q.repair_version = p.request_version
            ORDER BY q.repair_version
            """);
        await using var row = await query.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        Assert.Equal((3, false, "İlk sentetik kalite bulgusu", 1), (row.GetInt32(0), row.GetBoolean(1), row.GetString(2), row.GetInt32(3)));
        Assert.True(await row.ReadAsync());
        Assert.Equal((5, true, 2), (row.GetInt32(0), row.GetBoolean(1), row.GetInt32(3)));
        Assert.False(await row.ReadAsync());
    }

    private static async Task<RecordCentralQualityCheck> DecideAsync(CentralIntakeClient client, string tracking, bool passed)
    {
        var check = await client.ReadQualityAsync(tracking);
        var command = new RecordCentralQualityCheck(check.RepairVersion, check.Checklist.Select(test =>
            new QualityTestInput(test.Kind, passed || test.Kind != QualityTestKind.ReportedFault)).ToArray(),
            passed ? null : "İlk sentetik kalite bulgusu");
        await client.RecordQualityAsync(tracking, command);
        return command;
    }

    private static async Task<HttpStatusCode> ReturnAsync(HttpClient client, CentralIntakeRecord record)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch,
            $"/api/companies/1/branches/1/service-requests/{record.TrackingNumber}")
        {
            Content = JsonContent.Create(new { status = "Rework" })
        };
        request.Headers.IfMatch.Add(record.VersionTag!);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient Client(Uri endpoint, DemoBranchLogin login) => new(endpoint, login.CompanyId, login.BranchId, login.Token);

    private static async Task AssertStatusAsync(HttpClient client, string path, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
    }

    private static HttpClient RawClient(Uri endpoint, DemoBranchLogin login) => new()
    {
        BaseAddress = endpoint, DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
