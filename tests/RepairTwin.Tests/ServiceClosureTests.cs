using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class ServiceClosureTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClosedAt = ReceivedAt.AddHours(1);

    [Theory]
    [InlineData(ServiceStatus.Received, ServiceStatus.Cancelled)]
    [InlineData(ServiceStatus.UnderInspection, ServiceStatus.Cancelled)]
    [InlineData(ServiceStatus.UnderInspection, ServiceStatus.Unrepairable)]
    [InlineData(ServiceStatus.Rework, ServiceStatus.Cancelled)]
    [InlineData(ServiceStatus.Rework, ServiceStatus.Unrepairable)]
    public void SupportedStatusRecordsNormalizedClosureReason(ServiceStatus starting, ServiceStatus outcome)
    {
        var request = RequestAt(starting);
        var before = request.History.Count;
        request.Close(outcome, "  Sentetik kapanış gerekçesi.  ", ClosedAt);

        Assert.Equal(outcome, request.Status);
        Assert.Equal(before + 1, request.History.Count);
        var closure = request.History[^1];
        Assert.Equal(outcome, closure.Status);
        Assert.Equal("Sentetik kapanış gerekçesi.", closure.ClosureReason);
        Assert.Equal(ClosedAt, closure.ChangedAt);
    }

    [Theory]
    [InlineData(ServiceStatus.Received, ServiceStatus.Unrepairable)]
    [InlineData(ServiceStatus.Repaired, ServiceStatus.Cancelled)]
    [InlineData(ServiceStatus.Repaired, ServiceStatus.Unrepairable)]
    [InlineData(ServiceStatus.Delivered, ServiceStatus.Cancelled)]
    [InlineData(ServiceStatus.Delivered, ServiceStatus.Unrepairable)]
    [InlineData(ServiceStatus.Cancelled, ServiceStatus.Unrepairable)]
    [InlineData(ServiceStatus.Unrepairable, ServiceStatus.Cancelled)]
    public void DisallowedClosureLeavesTheAggregateUnchanged(ServiceStatus starting, ServiceStatus outcome)
    {
        var request = RequestAt(starting);
        var history = request.History.ToArray();

        Assert.Throws<InvalidOperationException>(() => request.Close(outcome, "Sentetik gerekçe", ClosedAt));
        Assert.Equal(starting, request.Status);
        Assert.Equal(history, request.History);
    }

    [Fact]
    public async Task ClosingReleasesOnlyItsReservationsAndKeepsConsumedStock()
    {
        await using var database = new SqliteFixture();
        var setup = await database.SeedAsync();

        await using (var validation = database.Open())
        {
            var intake = Intake(validation, ClosedAt);
            Assert.False(await intake.CloseAsync("RT-999999", setup.InspectionHistoryId, ServiceStatus.Unrepairable, "Bulunamadı"));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                intake.CloseAsync(setup.TrackingNumber, setup.ReceivedHistoryId, ServiceStatus.Unrepairable, "Eski sürüm"));
            await Assert.ThrowsAnyAsync<ArgumentException>(() =>
                intake.CloseAsync(setup.TrackingNumber, setup.InspectionHistoryId, ServiceStatus.Unrepairable, "  "));
        }
        await AssertOpenInventoryAsync(database, setup);

        await using (var closing = database.Open())
        {
            Assert.True(await Intake(closing, ClosedAt).CloseAsync(setup.TrackingNumber,
                setup.InspectionHistoryId, ServiceStatus.Unrepairable, "  Onarım mümkün değil.  "));
        }
        await AssertClosedInventoryAsync(database, setup, ServiceStatus.Unrepairable, "Onarım mümkün değil.", 3);
    }

    [Fact]
    public async Task DatabaseFailureOnSecondReleaseRollsBackStatusHistoryAndTheFirstRelease()
    {
        await using var database = new SqliteFixture();
        var setup = await database.SeedAsync();
        await using (var closing = database.Open())
        {
            await closing.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER test_reject_second_closure_release
                BEFORE INSERT ON PartStockMovements
                WHEN NEW.Kind = 3 AND EXISTS (
                    SELECT 1 FROM PartStockMovements WHERE WorkOrderId = NEW.WorkOrderId AND Kind = 3
                )
                BEGIN
                    SELECT RAISE(ABORT, 'test rejected second closure release');
                END;
                """);
            var exception = await Record.ExceptionAsync(() => Intake(closing, ClosedAt).CloseAsync(
                setup.TrackingNumber, setup.InspectionHistoryId, ServiceStatus.Cancelled, "Sentetik iptal"));
            var sqlite = Assert.IsType<SqliteException>(exception is DbUpdateException update ? update.InnerException : exception);
            Assert.Equal(1811, sqlite.SqliteExtendedErrorCode);
            Assert.Contains("test rejected second closure release", sqlite.Message);
        }

        await AssertOpenInventoryAsync(database, setup);
    }

    [Fact]
    public async Task ConcurrentClosuresAndReservationLeaveOneClosureAndNoOpenReservation()
    {
        await using var database = new SqliteFixture();
        var setup = await database.SeedAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellation = CloseAsync(ServiceStatus.Cancelled, "Sentetik iptal");
        var unrepairable = CloseAsync(ServiceStatus.Unrepairable, "Sentetik onarılamaz");
        var reserve = ReserveAsync();
        release.SetResult();

        var closures = await Task.WhenAll(cancellation, unrepairable);
        var winner = Assert.Single(closures, closure => closure.Succeeded);
        Assert.Single(closures, closure => !closure.Succeeded);
        var reservationWon = await reserve;
        await AssertClosedInventoryAsync(database, setup, winner.Outcome, winner.Reason, reservationWon ? 4 : 3);

        async Task<(bool Succeeded, ServiceStatus Outcome, string Reason)> CloseAsync(ServiceStatus outcome, string reason)
        {
            await release.Task.ConfigureAwait(false);
            await using var db = database.Open();
            try
            {
                Assert.True(await Intake(db, ClosedAt).CloseAsync(setup.TrackingNumber, setup.InspectionHistoryId, outcome, reason));
                return (true, outcome, reason);
            }
            catch (InvalidOperationException)
            {
                return (false, outcome, reason);
            }
        }

        async Task<bool> ReserveAsync()
        {
            await release.Task.ConfigureAwait(false);
            await using var db = database.Open();
            try
            {
                await new PartInventoryWorkspace(db, new FixedClock(ClosedAt)).ApplyToWorkOrderAsync(
                    setup.RequestId, setup.FirstPart, PartMovementKind.Reservation, 1);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    private static async Task AssertOpenInventoryAsync(SqliteFixture database, StockedJob setup)
    {
        await using var db = database.Open();
        var request = Assert.IsType<ServiceRequest>(await Intake(db, ClosedAt).FindAsync(setup.TrackingNumber));
        Assert.Equal(ServiceStatus.UnderInspection, request.Status);
        Assert.Equal(2, request.History.Count);
        Assert.Equal(setup.InspectionHistoryId, request.History[^1].Id);
        Assert.All(request.History, item => Assert.Null(item.ClosureReason));
        await AssertStockAsync(db, setup, firstReserved: 7, secondReserved: 6, ownFirst: 3, ownSecond: 6);
        Assert.Empty(await db.PartStockMovements.Where(movement => movement.Kind == PartMovementKind.Release).ToListAsync());
    }

    private static async Task AssertClosedInventoryAsync(SqliteFixture database, StockedJob setup, ServiceStatus outcome,
        string reason, int firstRelease)
    {
        await using var db = database.Open();
        var request = Assert.IsType<ServiceRequest>(await Intake(db, ClosedAt).FindAsync(setup.TrackingNumber));
        Assert.Equal(outcome, request.Status);
        Assert.Equal(new[] { ServiceStatus.Received, ServiceStatus.UnderInspection, outcome }, request.History.Select(item => item.Status));
        Assert.Equal(reason, request.History[^1].ClosureReason);
        await AssertStockAsync(db, setup, firstReserved: 4, secondReserved: 0, ownFirst: 0, ownSecond: 0);
        var movements = await db.PartStockMovements.Where(movement => movement.Kind == PartMovementKind.Release).ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.All(movements, movement =>
        {
            Assert.Equal(setup.RequestId, movement.WorkOrderId);
            Assert.Equal(ClosedAt, movement.RecordedAt);
        });
        Assert.Equal(firstRelease, Assert.Single(movements, movement => movement.StockPartId == setup.FirstPart).Quantity);
        Assert.Equal(6, Assert.Single(movements, movement => movement.StockPartId == setup.SecondPart).Quantity);
        var workshop = new WorkshopWorkspace(db);
        Assert.False(await workshop.IsWorkOrderOpenAsync(setup.RequestId));
        Assert.True(await workshop.IsWorkOrderOpenAsync(setup.OtherRequestId));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PartInventoryWorkspace(db, new FixedClock(ClosedAt)).ApplyToWorkOrderAsync(
                setup.RequestId, setup.FirstPart, PartMovementKind.Reservation, 1));
    }

    private static async Task AssertStockAsync(RepairTwinDbContext db, StockedJob setup, int firstReserved, int secondReserved,
        int ownFirst, int ownSecond)
    {
        var first = await db.StockParts.SingleAsync(part => part.Id == setup.FirstPart);
        var second = await db.StockParts.SingleAsync(part => part.Id == setup.SecondPart);
        Assert.Equal((8, firstReserved, 8 - firstReserved), (first.OnHand, first.Reserved, first.Available));
        Assert.Equal((20, secondReserved, 20 - secondReserved), (second.OnHand, second.Reserved, second.Available));
        var allocations = await db.PartAllocations.ToListAsync();
        Assert.Equal(3, allocations.Count);
        var firstOwn = Assert.Single(allocations, part => part.WorkOrderId == setup.RequestId && part.StockPartId == setup.FirstPart);
        var secondOwn = Assert.Single(allocations, part => part.WorkOrderId == setup.RequestId && part.StockPartId == setup.SecondPart);
        var other = Assert.Single(allocations, part => part.WorkOrderId == setup.OtherRequestId && part.StockPartId == setup.FirstPart);
        Assert.Equal((ownFirst, 2), (firstOwn.Reserved, firstOwn.Used));
        Assert.Equal((ownSecond, 0), (secondOwn.Reserved, secondOwn.Used));
        Assert.Equal((4, 0), (other.Reserved, other.Used));
    }

    private static ServiceRequest RequestAt(ServiceStatus status)
    {
        var request = ServiceRequest.Receive(1, "Sentetik arıza", ReceivedAt);
        if (status == ServiceStatus.Received)
        {
            return request;
        }
        if (status == ServiceStatus.Cancelled)
        {
            request.Close(ServiceStatus.Cancelled, "İlk iptal", ReceivedAt.AddMinutes(1));
            return request;
        }

        request.BeginInspection(ReceivedAt.AddMinutes(1));
        if (status == ServiceStatus.UnderInspection)
        {
            return request;
        }
        if (status == ServiceStatus.Unrepairable)
        {
            request.Close(ServiceStatus.Unrepairable, "İlk kapanış", ReceivedAt.AddMinutes(2));
            return request;
        }

        request.CompleteRepair("Sentetik onarım", ReceivedAt.AddMinutes(2));
        if (status == ServiceStatus.Delivered)
        {
            request.Deliver(ReceivedAt.AddMinutes(3));
        }
        if (status == ServiceStatus.Rework)
        {
            var results = QualityChecklist.For(null).Select(test => new QualityTestInput(test.Kind, false)).ToArray();
            var check = QualityCheck.Record(request, null, results, "Sentetik başarısız kontrol", ReceivedAt.AddMinutes(3), null);
            request.ReopenForRepair(check, ReceivedAt.AddMinutes(4));
        }
        return request;
    }

    private static ServiceIntake Intake(RepairTwinDbContext db, DateTimeOffset now) =>
        new(new SqliteServiceRequestStore(db), new FixedClock(now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed record StockedJob(string TrackingNumber, int RequestId, int OtherRequestId, int ReceivedHistoryId,
        int InspectionHistoryId, int FirstPart, int SecondPart);

    private sealed class SqliteFixture : IAsyncDisposable
    {
        private readonly string path = Path.Combine(Path.GetTempPath(), $"RepairTwin-Closure-{Guid.NewGuid():N}.sqlite");

        public RepairTwinDbContext Open() => new(RepairTwinDbContext.CreateOptions(path));

        public async Task<StockedJob> SeedAsync()
        {
            await using var db = Open();
            await db.Database.MigrateAsync();
            var customer = new Customer("Sentetik müşteri");
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var device = new Device(customer.Id, "Sentetik cihaz");
            db.Devices.Add(device);
            await db.SaveChangesAsync();
            var first = await Intake(db, ReceivedAt).OpenAsync(device.Id, "Kapanacak arıza");
            var second = await Intake(db, ReceivedAt).OpenAsync(device.Id, "Açık kalacak arıza");
            var workshop = new WorkshopWorkspace(db);
            var technician = await workshop.AddTechnicianAsync("Sentetik teknisyen", null);
            await workshop.SaveWorkOrderAsync(first.Id, technician, WorkPriority.Normal, null, null, null);
            await workshop.SaveWorkOrderAsync(second.Id, technician, WorkPriority.Normal, null, null, null);
            Assert.True(await Intake(db, ReceivedAt.AddMinutes(1)).BeginInspectionAsync(first.TrackingNumber));

            var inventory = new PartInventoryWorkspace(db, new FixedClock(ReceivedAt.AddMinutes(2)));
            var firstPart = await inventory.AddPartAsync("E2-AA", "Sentetik kablo");
            var secondPart = await inventory.AddPartAsync("E2-BB", "Sentetik adaptör");
            await inventory.ReceiveAsync(firstPart, 10);
            await inventory.ReceiveAsync(secondPart, 20);
            await inventory.ApplyToWorkOrderAsync(first.Id, firstPart, PartMovementKind.Reservation, 5);
            await inventory.ApplyToWorkOrderAsync(first.Id, firstPart, PartMovementKind.Consumption, 2);
            await inventory.ApplyToWorkOrderAsync(first.Id, secondPart, PartMovementKind.Reservation, 6);
            await inventory.ApplyToWorkOrderAsync(second.Id, firstPart, PartMovementKind.Reservation, 4);
            return new StockedJob(first.TrackingNumber, first.Id, second.Id, first.History[0].Id, first.History[^1].Id, firstPart, secondPart);
        }

        public async ValueTask DisposeAsync()
        {
            await using var db = Open();
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            File.Delete(path);
        }
    }
}
