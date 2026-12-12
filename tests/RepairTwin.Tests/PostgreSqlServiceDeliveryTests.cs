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

public sealed class PostgreSqlServiceDeliveryTests
{
    private const string Path = "/api/companies/1/branches/1/service-requests/";

    [PostgreSqlFact]
    public async Task DeliveryRequiresThePassedQualityCheckForTheCurrentRepairAndWritesOnlyOnce()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        using var dispatcher = Client(endpoint, planner);
        using var repairer = Client(endpoint, Login(logins, "e2-technician-1-1"));
        using var qa = Client(endpoint, Login(logins, "e1-auditor-1-1"));
        using var outside = RawClient(endpoint, Login(logins, "e1-staff-1-2"));
        using var dispatchHttp = RawClient(endpoint, planner);
        using var repairHttp = RawClient(endpoint, Login(logins, "e2-technician-1-1"));

        var failed = await RepairAsync(dispatcher, repairer, planner.DeviceId);
        Assert.Equal(HttpStatusCode.Conflict, await DeliverAsync(dispatchHttp, failed.TrackingNumber, failed.VersionTag));
        await RecordQualityAsync(qa, failed.TrackingNumber, passed: false);
        Assert.Equal(HttpStatusCode.Conflict, await DeliverAsync(dispatchHttp, failed.TrackingNumber, failed.VersionTag));
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.service_request_deliveries
                (company_id, branch_id, request_id, request_version, repair_version, delivered_by, delivered_at)
            VALUES (1, 1, 1, 4, 3, 'e1-staff-1-1', now());
            """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, blocked.SqlState);
        Assert.Equal("delivery_requires_passed_quality", blocked.ConstraintName);

        var ready = await RepairAsync(dispatcher, repairer, planner.DeviceId);
        await RecordQualityAsync(qa, ready.TrackingNumber, passed: true);
        Assert.Equal(HttpStatusCode.Forbidden, await DeliverAsync(outside, ready.TrackingNumber, ready.VersionTag));
        Assert.Equal(HttpStatusCode.Forbidden, await DeliverAsync(repairHttp, ready.TrackingNumber, ready.VersionTag));
        var attempts = await Task.WhenAll(DeliverAsync(dispatchHttp, ready.TrackingNumber, ready.VersionTag),
            DeliverAsync(dispatchHttp, ready.TrackingNumber, ready.VersionTag));
        Assert.Single(attempts, status => status == HttpStatusCode.NoContent);
        Assert.Single(attempts, status => status == HttpStatusCode.PreconditionFailed);

        var delivered = await dispatcher.FindAsync(ready.TrackingNumber);
        Assert.Equal(ServiceStatus.Delivered, delivered.Status);
        Assert.Equal("\"rt-2-v4\"", delivered.VersionTag?.Tag);
        Assert.Equal(new[] { ServiceStatus.Received, ServiceStatus.UnderInspection, ServiceStatus.Repaired, ServiceStatus.Delivered },
            delivered.History.Select(item => item.Status));
        Assert.Equal(HttpStatusCode.Conflict, await DeliverAsync(dispatchHttp, ready.TrackingNumber, delivered.VersionTag));
        Assert.Equal(ServiceStatus.Repaired, (await dispatcher.FindAsync(failed.TrackingNumber)).Status);
        Assert.Equal(1L, await DeliveriesAsync(database));
    }

    [PostgreSqlFact]
    public async Task FailedDeliveryWriteRollsBackItsVersionAndKeepsThePassedCheck()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var planner = Login(logins, "e1-staff-1-1");
        using var dispatcher = Client(endpoint, planner);
        using var repairer = Client(endpoint, Login(logins, "e2-technician-1-1"));
        using var qa = Client(endpoint, Login(logins, "e1-auditor-1-1"));
        using var dispatchHttp = RawClient(endpoint, planner);
        var ready = await RepairAsync(dispatcher, repairer, planner.DeviceId);
        await RecordQualityAsync(qa, ready.TrackingNumber, passed: true);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_delivery() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Synthetic delivery event failure';
            END; $$;
            CREATE TRIGGER reject_delivery BEFORE INSERT ON repairtwin_e1.service_request_deliveries
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_delivery();
            """);

        Assert.Equal(HttpStatusCode.InternalServerError, await DeliverAsync(dispatchHttp, ready.TrackingNumber, ready.VersionTag));
        var original = await dispatcher.FindAsync(ready.TrackingNumber);
        Assert.Equal(ready.VersionTag, original.VersionTag);
        Assert.Equal(ServiceStatus.Repaired, original.Status);
        Assert.True((await dispatcher.ReadQualityAsync(ready.TrackingNumber)).Result!.Passed);
        Assert.Equal(0L, await DeliveriesAsync(database));
    }

    private static async Task<CentralIntakeRecord> RepairAsync(CentralIntakeClient dispatcher, CentralIntakeClient technician, int deviceId)
    {
        var tracking = await dispatcher.SubmitAcceptanceAsync(dispatcher.PrepareAcceptance(deviceId, "Sentetik teslim kabulü"));
        var candidate = Assert.Single(await dispatcher.ListWorkshopTechniciansAsync());
        await dispatcher.AssignWorkOrderAsync(tracking, new AssignWorkOrder(candidate.Id, WorkPriority.Normal),
            await dispatcher.ReadWorkOrderAsync(tracking));
        await dispatcher.StartInspectionAsync(await dispatcher.FindAsync(tracking));
        await technician.CompleteRepairAsync(await technician.FindAsync(tracking), "Sentetik teslim onarımı");
        return await dispatcher.FindAsync(tracking);
    }

    private static async Task RecordQualityAsync(CentralIntakeClient inspector, string trackingNumber, bool passed)
    {
        var check = await inspector.ReadQualityAsync(trackingNumber);
        var results = check.Checklist.Select(test => new QualityTestInput(test.Kind, passed || test.Kind != QualityTestKind.ReportedFault)).ToArray();
        await inspector.RecordQualityAsync(trackingNumber, new RecordCentralQualityCheck(check.RepairVersion, results,
            passed ? null : "Sentetik başarısız kontrol bulgusu"));
    }

    private static async Task<HttpStatusCode> DeliverAsync(HttpClient client, string tracking, EntityTagHeaderValue? tag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, Path + tracking)
        {
            Content = JsonContent.Create(new { status = "Delivered" })
        };
        request.Headers.IfMatch.Add(tag!);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task<long> DeliveriesAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var query = source.CreateCommand("SELECT count(*) FROM repairtwin_e1.service_request_deliveries");
        return (long)(await query.ExecuteScalarAsync())!;
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient Client(Uri endpoint, DemoBranchLogin login) => new(endpoint, login.CompanyId, login.BranchId, login.Token);

    private static HttpClient RawClient(Uri endpoint, DemoBranchLogin login) => new()
    {
        BaseAddress = endpoint, DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
