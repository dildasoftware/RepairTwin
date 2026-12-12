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

public sealed class PostgreSqlWorkOrderPartMovementTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<PartMovementKind>(allowIntegerValues: false) }
    };

    [PostgreSqlFact]
    public async Task ConcurrentOrdersCannotReserveTheSameLastPartAndReplaysDoNotMoveItAgain()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var staff = Login(logins, "e1-staff-1-1");
        using var desk = CentralClient(origin, staff);
        using var repairer = CentralClient(origin, Login(logins, "e2-technician-1-1"));
        using var inspector = CentralClient(origin, Login(logins, "e1-auditor-1-1"));
        using var writer = RawClient(origin, staff);
        using var outside = RawClient(origin, Login(logins, "e1-staff-1-2"));
        using var auditor = RawClient(origin, Login(logins, "e1-auditor-1-1"));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.warehouse_stock SET on_hand = 1
            WHERE company_id = 1 AND branch_id = 1 AND warehouse_id = 1;
            """);
        var orderOne = await OpenOrderAsync(desk, staff.DeviceId);
        var orderTwo = await OpenOrderAsync(desk, staff.DeviceId);
        var first = new RecordCentralPartMovement(Guid.NewGuid(), 1, 1, PartMovementKind.Reservation, 1);
        var second = first with { OperationId = Guid.NewGuid() };
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(outside, orderOne, first));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(auditor, orderOne, first));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(writer, orderOne, first with { OperationId = Guid.Empty }));
        Assert.Equal(HttpStatusCode.PreconditionRequired, await PostAsync(writer, orderOne, first, version: null));
        var race = await Task.WhenAll(PostAsync(writer, orderOne, first), PostAsync(writer, orderTwo, second));
        Assert.Single(race, status => status == HttpStatusCode.NoContent);
        Assert.Single(race, status => status == HttpStatusCode.Conflict);
        var (winner, reservation, loser, retry) = race[0] == HttpStatusCode.NoContent
            ? (orderOne, first, orderTwo, second) : (orderTwo, second, orderOne, first);
        var replay = await Task.WhenAll(PostAsync(writer, winner, reservation), PostAsync(writer, winner, reservation));
        Assert.All(replay, status => Assert.Equal(HttpStatusCode.NoContent, status));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(writer, winner, reservation with { Quantity = 2 }));
        Assert.Equal((1, 1, 1L, 1L), await SnapshotAsync(database, partId: 1));
        var winnerStock = await desk.ReadWorkOrderStockAsync(winner, 1);
        var loserStock = await desk.ReadWorkOrderStockAsync(loser, 1);
        Assert.Equal(2, winnerStock.Page.RequestVersion);
        Assert.True(winnerStock.Page.CanMove);
        Assert.Equal(1, Assert.Single(winnerStock.Page.Items, item => item.Stock.PartId == 1).ReservedForOrder);
        var blockedPart = Assert.Single(loserStock.Page.Items, item => item.Stock.PartId == 1);
        Assert.Equal(0, blockedPart.ReservedForOrder);
        Assert.Equal(0, blockedPart.Stock.Available);
        using var denied = await outside.GetAsync($"/api/companies/1/branches/1/service-requests/{winner}/work-order/parts?warehouseId=1");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var ready = await repairer.FindAsync(winner);
        var openReservation = await Assert.ThrowsAsync<HttpRequestException>(() => repairer.CompleteRepairAsync(ready, "Sentetik parça onarımı"));
        Assert.Equal(HttpStatusCode.Conflict, openReservation.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(writer, winner, reservation with
        {
            OperationId = Guid.NewGuid(),
            Kind = PartMovementKind.Release
        }));
        Assert.Equal((1, 0, 1L, 2L), await SnapshotAsync(database, partId: 1));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(writer, loser, retry));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(writer, loser, retry with
        {
            OperationId = Guid.NewGuid(),
            Kind = PartMovementKind.Consumption
        }));
        Assert.Equal((0, 0, 2L, 4L), await SnapshotAsync(database, partId: 1));
        await repairer.CompleteRepairAsync(await repairer.FindAsync(loser), "Parça kullanıldı ve sentetik onarım tamamlandı");
        Assert.Equal(ServiceStatus.Repaired, (await desk.FindAsync(loser)).Status);
        var completedStock = await desk.ReadWorkOrderStockAsync(loser, 1, afterPartId: 1);
        Assert.False(completedStock.Page.CanMove);
        Assert.Equal(2, Assert.Single(completedStock.Page.Items).Stock.PartId);
        Assert.Equal(1, Assert.Single((await desk.ReadWorkOrderStockAsync(loser, 1)).Page.Items, item => item.Stock.PartId == 1).UsedForOrder);
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(writer, loser, retry));
        Assert.Equal(HttpStatusCode.PreconditionFailed, await PostAsync(writer, loser, retry with { OperationId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(writer, loser, retry with { OperationId = Guid.NewGuid() }, version: 3));

        var quality = await inspector.ReadQualityAsync(loser);
        await inspector.RecordQualityAsync(loser, new RecordCentralQualityCheck(quality.RepairVersion,
            quality.Checklist.Select(item => new QualityTestInput(item.Kind, item.Kind != QualityTestKind.ReportedFault)).ToArray(),
            "Sentetik tekrar onarım bulgusu"));
        await desk.ReturnForRepairAsync(await desk.FindAsync(loser));
        var laterReservation = new RecordCentralPartMovement(Guid.NewGuid(), 1, 2, PartMovementKind.Reservation, 1);
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(writer, loser, laterReservation, version: 4));
        var delayed = laterReservation with { OperationId = Guid.NewGuid(), Kind = PartMovementKind.Consumption };
        Assert.Equal(HttpStatusCode.PreconditionFailed, await PostAsync(writer, loser, delayed, version: 2));
        Assert.Equal((1, 1, 1L, 1L), await SnapshotAsync(database, partId: 2));
        var reopened = await desk.ReadWorkOrderStockAsync(loser, 1);
        Assert.Equal(4, reopened.Page.RequestVersion);
        Assert.True(reopened.Page.CanMove);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions
            WHERE role_code = 'intake_operator' AND permission_code = 'inventory.allocate';
            """);
        Assert.False((await desk.ReadWorkOrderStockAsync(loser, 1)).Page.CanMove);
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(writer, loser, delayed, version: 4));
    }

    [PostgreSqlFact]
    public async Task AFailedMovementRollsBackBalanceAndAllocationBeforeTheSameOperationRetries()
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
        var reservation = new RecordCentralPartMovement(Guid.NewGuid(), 1, 1, PartMovementKind.Reservation, 2);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_stock_movement() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Synthetic stock movement rejection';
            END; $$;
            CREATE TRIGGER reject_stock_movement BEFORE INSERT ON repairtwin_e1.work_order_part_movements
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_stock_movement();
            """);
        Assert.Equal(HttpStatusCode.InternalServerError, await PostAsync(writer, order, reservation));
        Assert.Equal((8, 0, 0L, 0L), await SnapshotAsync(database, partId: 1));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DROP TRIGGER reject_stock_movement ON repairtwin_e1.work_order_part_movements;
            """);
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(writer, order, reservation));
        Assert.Equal((8, 2, 1L, 1L), await SnapshotAsync(database, partId: 1));
    }

    [PostgreSqlFact]
    public async Task ConcurrentRepairCompletionAndReservationLeaveOneConsistentOutcome()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var staff = Login(logins, "e1-staff-1-1");
        using var desk = CentralClient(origin, staff);
        using var writer = RawClient(origin, staff);
        using var technician = RawClient(origin, Login(logins, "e2-technician-1-1"));
        var order = await OpenOrderAsync(desk, staff.DeviceId);
        using var completion = new HttpRequestMessage(HttpMethod.Patch, $"/api/companies/1/branches/1/service-requests/{order}")
        {
            Content = JsonContent.Create(new { status = "Repaired", repairNote = "Sentetik eşzamanlı onarım" })
        };
        completion.Headers.IfMatch.Add((await desk.FindAsync(order)).VersionTag!);
        var reserve = PostAsync(writer, order, new RecordCentralPartMovement(Guid.NewGuid(), 1, 1, PartMovementKind.Reservation, 1));
        var finish = technician.SendAsync(completion);
        using var response = await finish;
        if (await reserve == HttpStatusCode.NoContent)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(ServiceStatus.UnderInspection, (await desk.FindAsync(order)).Status);
            Assert.Equal((8, 1, 1L, 1L), await SnapshotAsync(database, partId: 1));
        }
        else
        {
            Assert.Equal(HttpStatusCode.PreconditionFailed, await reserve);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(ServiceStatus.Repaired, (await desk.FindAsync(order)).Status);
            Assert.Equal((8, 0, 0L, 0L), await SnapshotAsync(database, partId: 1));
        }
    }

    private static async Task<string> OpenOrderAsync(CentralIntakeClient desk, int deviceId)
    {
        var tracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(deviceId, "Sentetik parça işi"));
        var technician = Assert.Single(await desk.ListWorkshopTechniciansAsync());
        await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(technician.Id, WorkPriority.Normal), await desk.ReadWorkOrderAsync(tracking));
        await desk.StartInspectionAsync(await desk.FindAsync(tracking));
        return tracking;
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, string tracking, RecordCentralPartMovement command, int? version = 2)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/companies/1/branches/1/service-requests/{tracking}/work-order/parts/movements")
        {
            Content = JsonContent.Create(command, options: Json)
        };
        if (version.HasValue)
        {
            Assert.True(ServiceRequest.TryParseTrackingNumber(tracking, out var id));
            request.Headers.IfMatch.Add(new EntityTagHeaderValue(FormattableString.Invariant($"\"rt-{id}-v{version}\"")));
        }
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task<(int OnHand, int Reserved, long Allocations, long Movements)> SnapshotAsync(PostgreSqlTestDatabase database, int partId)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var query = source.CreateCommand("""
            SELECT on_hand, reserved,
                (SELECT count(*) FROM repairtwin_e1.work_order_part_allocations WHERE company_id = 1 AND branch_id = 1 AND part_id = $1),
                (SELECT count(*) FROM repairtwin_e1.work_order_part_movements WHERE company_id = 1 AND branch_id = 1 AND part_id = $1)
            FROM repairtwin_e1.warehouse_stock WHERE company_id = 1 AND branch_id = 1 AND warehouse_id = 1 AND part_id = $1
            """);
        query.Parameters.Add(new NpgsqlParameter { Value = partId });
        await using var row = await query.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        return (row.GetInt32(0), row.GetInt32(1), row.GetInt64(2), row.GetInt64(3));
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
