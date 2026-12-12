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

public sealed class PostgreSqlServiceClosureTests
{
    [PostgreSqlFact]
    public async Task ConcurrentClosureReleasesOnlyItsReservationsAndBlocksFurtherWork()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var staff = Login(logins, "e1-staff-1-1");
        using var desk = CentralClient(origin, staff);
        using var writer = RawClient(origin, staff);
        using var outsider = RawClient(origin, Login(logins, "e1-staff-1-2"));
        using var technician = CentralClient(origin, Login(logins, "e2-technician-1-1"));
        var first = await OpenOrderAsync(desk, staff.DeviceId);
        var second = await OpenOrderAsync(desk, staff.DeviceId);
        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(writer, first, 1, 3, "Reservation"));
        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(writer, first, 1, 1, "Consumption"));
        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(writer, second, 1, 1, "Reservation"));
        Assert.Equal(HttpStatusCode.Forbidden, await CloseAsync(outsider, first, "Cancelled", "Başka şube"));
        Assert.Equal(HttpStatusCode.BadRequest, await CloseAsync(writer, first, "Cancelled", " "));
        var race = await Task.WhenAll(CloseAsync(writer, first, "Unrepairable", "Kart onarılamadı"),
            CloseAsync(writer, first, "Unrepairable", "Kart onarılamadı"));
        Assert.Single(race, status => status == HttpStatusCode.NoContent);
        Assert.Single(race, status => status == HttpStatusCode.PreconditionFailed);

        var closed = await desk.FindAsync(first.TrackingNumber);
        Assert.Equal(ServiceStatus.Unrepairable, closed.Status);
        Assert.Equal("\"rt-1-v3\"", closed.VersionTag?.Tag);
        Assert.Equal("Kart onarılamadı", closed.History[^1].ClosureReason);
        Assert.Contains((await desk.ReadQueueAsync()).Items, item => item.TrackingNumber == first.TrackingNumber && item.Status == ServiceStatus.Unrepairable);
        var firstStock = await desk.ReadWorkOrderStockAsync(first.TrackingNumber, 1);
        var secondStock = await desk.ReadWorkOrderStockAsync(second.TrackingNumber, 1);
        Assert.False(firstStock.Page.CanMove);
        Assert.Equal((7, 1, 0, 1), Amounts(firstStock, partId: 1));
        Assert.Equal((7, 1, 1, 0), Amounts(secondStock, partId: 1));
        Assert.Equal(1L, await ClosureReleaseCountAsync(database));
        Assert.Equal(HttpStatusCode.Conflict, await MoveAsync(writer, closed, 1, 1, "Reservation"));
        var repairDenied = await Assert.ThrowsAsync<HttpRequestException>(() => technician.CompleteRepairAsync(closed, "Sentetik geç onarım"));
        Assert.Equal(HttpStatusCode.Conflict, repairDenied.StatusCode);
        var candidate = Assert.Single(await desk.ListWorkshopTechniciansAsync());
        var previousPlan = await desk.ReadWorkOrderAsync(first.TrackingNumber);
        var planDenied = await Assert.ThrowsAsync<HttpRequestException>(() => desk.AssignWorkOrderAsync(first.TrackingNumber,
            new AssignWorkOrder(candidate.Id, WorkPriority.High), previousPlan));
        Assert.Equal(HttpStatusCode.Conflict, planDenied.StatusCode);

        var receivedTracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(staff.DeviceId, "Sentetik iptal"));
        var received = await desk.FindAsync(receivedTracking);
        Assert.Equal(HttpStatusCode.Conflict, await CloseAsync(writer, received, "Unrepairable", "Henüz atölyeye alınmadı"));
        Assert.Equal(HttpStatusCode.NoContent, await CloseAsync(writer, received, "Cancelled", "Müşteri kabulü iptal etti"));
        var cancelled = await desk.FindAsync(receivedTracking);
        Assert.Equal(ServiceStatus.Cancelled, cancelled.Status);
        var inspectionDenied = await Assert.ThrowsAsync<HttpRequestException>(() => desk.StartInspectionAsync(cancelled));
        Assert.Equal(HttpStatusCode.Conflict, inspectionDenied.StatusCode);

        var racingOrder = await OpenOrderAsync(desk, staff.DeviceId);
        var competingMovement = MoveAsync(writer, racingOrder, 1, 1, "Reservation");
        var competingClosure = CloseAsync(writer, racingOrder, "Cancelled", "Sentetik stok yarışı");
        Assert.Equal(HttpStatusCode.NoContent, await competingClosure);
        var movement = await competingMovement;
        Assert.True(movement is HttpStatusCode.NoContent or HttpStatusCode.PreconditionFailed);
        var afterRace = await desk.ReadWorkOrderStockAsync(racingOrder.TrackingNumber, 1);
        Assert.False(afterRace.Page.CanMove);
        Assert.Equal((7, 1, 0, 0), Amounts(afterRace, partId: 1));
        Assert.Equal(movement == HttpStatusCode.NoContent ? 2L : 1L, await ClosureReleaseCountAsync(database));
    }

    [PostgreSqlFact]
    public async Task FailureInTheSecondReleaseRollsBackVersionClosureAndBothStockBalances()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var staff = Login(logins, "e1-staff-1-1");
        using var desk = CentralClient(origin, staff);
        using var writer = RawClient(origin, staff);
        var order = await OpenOrderAsync(desk, staff.DeviceId);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.warehouse_stock SET on_hand = 4
            WHERE company_id = 1 AND branch_id = 1 AND warehouse_id = 1 AND part_id = 2;
            """);
        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(writer, order, 1, 2, "Reservation"));
        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(writer, order, 2, 3, "Reservation"));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_closure_release() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.kind = 3 AND NEW.part_id = 2 THEN RAISE EXCEPTION 'Synthetic closure rollback'; END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER reject_closure_release BEFORE INSERT ON repairtwin_e1.work_order_part_movements
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_closure_release();
            """);
        Assert.Equal(HttpStatusCode.InternalServerError, await CloseAsync(writer, order, "Cancelled", "Sentetik iptal provası"));
        var stillOpen = await desk.FindAsync(order.TrackingNumber);
        Assert.Equal(ServiceStatus.UnderInspection, stillOpen.Status);
        Assert.Equal(order.VersionTag?.Tag, stillOpen.VersionTag?.Tag);
        var before = await desk.ReadWorkOrderStockAsync(order.TrackingNumber, 1);
        Assert.Equal((8, 2, 2, 0), Amounts(before, partId: 1));
        Assert.Equal((4, 3, 3, 0), Amounts(before, partId: 2));
        Assert.Equal(0L, await ClosureReleaseCountAsync(database));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DROP TRIGGER reject_closure_release ON repairtwin_e1.work_order_part_movements;
            """);
        Assert.Equal(HttpStatusCode.NoContent, await CloseAsync(writer, order, "Cancelled", "Sentetik iptal provası"));
        var after = await desk.ReadWorkOrderStockAsync(order.TrackingNumber, 1);
        Assert.False(after.Page.CanMove);
        Assert.Equal((8, 0, 0, 0), Amounts(after, partId: 1));
        Assert.Equal((4, 0, 0, 0), Amounts(after, partId: 2));
        Assert.Equal(2L, await ClosureReleaseCountAsync(database));
    }

    private static async Task<CentralIntakeRecord> OpenOrderAsync(CentralIntakeClient desk, int deviceId)
    {
        var tracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(deviceId, "Sentetik kapanış işi"));
        var technician = Assert.Single(await desk.ListWorkshopTechniciansAsync());
        await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(technician.Id, WorkPriority.Normal), await desk.ReadWorkOrderAsync(tracking));
        await desk.StartInspectionAsync(await desk.FindAsync(tracking));
        return await desk.FindAsync(tracking);
    }

    private static Task<HttpStatusCode> CloseAsync(HttpClient client, CentralIntakeRecord record, string status, string reason) =>
        SendAsync(client, HttpMethod.Patch, record, "", new { status, closureReason = reason });

    private static Task<HttpStatusCode> MoveAsync(HttpClient client, CentralIntakeRecord record, int partId, int quantity, string kind) =>
        SendAsync(client, HttpMethod.Post, record, "/work-order/parts/movements",
            new { operationId = Guid.NewGuid(), warehouseId = 1, partId, kind, quantity });

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, CentralIntakeRecord record, string suffix, object body)
    {
        using var request = new HttpRequestMessage(method, $"/api/companies/1/branches/1/service-requests/{record.TrackingNumber}{suffix}")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.IfMatch.Add(record.VersionTag!);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static (int Physical, int WarehouseReserved, int OrderReserved, int Used) Amounts(CentralWorkOrderStockView view, int partId)
    {
        var row = Assert.Single(view.Page.Items, item => item.Stock.PartId == partId);
        return (row.Stock.OnHand, row.Stock.Reserved, row.ReservedForOrder, row.UsedForOrder);
    }

    private static async Task<long> ClosureReleaseCountAsync(PostgreSqlTestDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var query = source.CreateCommand("""
            SELECT count(*)
            FROM repairtwin_e1.work_order_part_movements m JOIN repairtwin_e1.service_request_closures c
                USING (company_id, branch_id, request_id, request_version)
            WHERE m.kind = 3
            """);
        return Assert.IsType<long>(await query.ExecuteScalarAsync());
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient CentralClient(Uri origin, DemoBranchLogin login) =>
        new(origin, login.CompanyId, login.BranchId, login.Token);

    private static HttpClient RawClient(Uri origin, DemoBranchLogin login) => new()
    {
        BaseAddress = origin,
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
