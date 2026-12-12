using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class StockThresholdTests
{
    private static readonly DateTimeOffset RecordedAt = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ThresholdIsOptionalAndIncludesTheAvailableStockBoundary()
    {
        var part = new StockPart("TEST-PART", "Sentetik parça");
        Assert.Null(part.ReorderThreshold);
        Assert.False(part.NeedsReorder);

        part.SetReorderThreshold(0);
        Assert.Equal(0, part.ReorderThreshold);
        Assert.True(part.NeedsReorder);
        part.Receive(5);
        Assert.False(part.NeedsReorder);

        part.SetReorderThreshold(5);
        Assert.True(part.NeedsReorder);
        part.SetReorderThreshold(4);
        Assert.False(part.NeedsReorder);
        part.SetReorderThreshold(StockPart.StockLimit);
        Assert.Equal(StockPart.StockLimit, part.ReorderThreshold);
        Assert.True(part.NeedsReorder);

        part.SetReorderThreshold(null);
        Assert.Null(part.ReorderThreshold);
        Assert.False(part.NeedsReorder);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(StockPart.StockLimit + 1)]
    public void InvalidThresholdLeavesThePreviousThresholdInPlace(int invalid)
    {
        var part = new StockPart("TEST-PART", "Sentetik parça");
        part.SetReorderThreshold(5);

        Assert.ThrowsAny<ArgumentException>(() => part.SetReorderThreshold(invalid));
        Assert.Equal(5, part.ReorderThreshold);
    }

    [Fact]
    public async Task SavedThresholdTracksReservationsAndReleaseWithoutWritingStockMovements()
    {
        await using var fixture = new SqliteFixture();
        int partId;
        int orderId;
        await using (var db = fixture.Open())
        {
            await db.Database.MigrateAsync();
            var intake = new IntakeWorkspace(db);
            var customerId = await intake.AddCustomerAsync("Sentetik müşteri", null);
            var deviceId = await intake.AddDeviceAsync(customerId, "Sentetik cihaz", null);
            orderId = (await intake.Intake.OpenAsync(deviceId, "Sentetik arıza")).Id;
            var technicianId = await intake.Workshop.AddTechnicianAsync("Sentetik teknisyen", null);
            await intake.Workshop.SaveWorkOrderAsync(orderId, technicianId, WorkPriority.Normal, null, null, null);

            var inventory = new PartInventoryWorkspace(db, new FixedClock(RecordedAt));
            partId = await inventory.AddPartAsync("TEST-RESERVE", "Sentetik kablo");
            await inventory.ReceiveAsync(partId, 10);
            await inventory.SetReorderThresholdAsync(partId, 4);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => inventory.SetReorderThresholdAsync(partId, -1));
            Assert.Equal(PartMovementKind.Receipt, Assert.Single(await inventory.ListMovementsAsync(partId)).Kind);
        }

        await using (var db = fixture.Open())
        {
            var inventory = new PartInventoryWorkspace(db, new FixedClock(RecordedAt.AddMinutes(1)));
            var before = Assert.Single(await inventory.ListPartsAsync());
            Assert.Equal(4, before.ReorderThreshold);
            Assert.Equal((10, 0, 10), (before.OnHand, before.Reserved, before.Available));
            Assert.False(before.NeedsReorder);

            await inventory.ApplyToWorkOrderAsync(orderId, partId, PartMovementKind.Reservation, 6);
            var reserved = Assert.Single(await inventory.ListPartsAsync());
            Assert.Equal((10, 6, 4), (reserved.OnHand, reserved.Reserved, reserved.Available));
            Assert.True(reserved.NeedsReorder);

            await inventory.ApplyToWorkOrderAsync(orderId, partId, PartMovementKind.Release, 1);
            var released = Assert.Single(await inventory.ListPartsAsync());
            Assert.Equal((10, 5, 5), (released.OnHand, released.Reserved, released.Available));
            Assert.False(released.NeedsReorder);

            await inventory.SetReorderThresholdAsync(partId, 5);
            Assert.True(Assert.Single(await inventory.ListPartsAsync()).NeedsReorder);
            await inventory.SetReorderThresholdAsync(partId, null);
        }

        await using (var db = fixture.Open())
        {
            var inventory = new PartInventoryWorkspace(db, new FixedClock(RecordedAt.AddMinutes(2)));
            var persisted = Assert.Single(await inventory.ListPartsAsync());
            Assert.Null(persisted.ReorderThreshold);
            Assert.False(persisted.NeedsReorder);
            Assert.Equal((10, 5, 5), (persisted.OnHand, persisted.Reserved, persisted.Available));
            Assert.Equal(new[] { (PartMovementKind.Receipt, 10), (PartMovementKind.Reservation, 6), (PartMovementKind.Release, 1) },
                (await inventory.ListMovementsAsync(partId)).OrderBy(movement => movement.Id)
                    .Select(movement => (movement.Kind, movement.Quantity)));
        }
    }

    [Fact]
    public async Task UpgradingPreservesExistingPartsAndStockMovementsWithNoThreshold()
    {
        await using var fixture = new SqliteFixture();
        await using (var previous = fixture.Open())
        {
            await previous.Database.MigrateAsync("20261212030114_RecordServiceClosureReason");
            await previous.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO StockParts (Id, Code, Name, OnHand, Reserved)
                VALUES (1, 'LEGACY-EMPTY', 'Eski boş parça', 0, 0), (2, 'LEGACY-STOCK', 'Eski stok', 7, 0);
                INSERT INTO PartStockMovements (Id, StockPartId, Kind, Quantity, RecordedAt)
                VALUES (20, 2, 1, 7, {RecordedAt.UtcTicks});
                """);
        }

        await using var upgraded = fixture.Open();
        await upgraded.Database.MigrateAsync();
        var inventory = new PartInventoryWorkspace(upgraded, new FixedClock(RecordedAt));
        var parts = await inventory.ListPartsAsync();
        Assert.Collection(parts,
            empty => Assert.Equal(("LEGACY-EMPTY", 0, 0), (empty.Code, empty.OnHand, empty.Reserved)),
            stocked => Assert.Equal(("LEGACY-STOCK", 7, 0), (stocked.Code, stocked.OnHand, stocked.Reserved)));
        Assert.All(parts, part =>
        {
            Assert.Null(part.ReorderThreshold);
            Assert.False(part.NeedsReorder);
        });
        var movement = Assert.Single(await inventory.ListMovementsAsync(2));
        Assert.Equal((20, PartMovementKind.Receipt, 7, RecordedAt), (movement.Id, movement.Kind, movement.Quantity, movement.RecordedAt));
        await inventory.SetReorderThresholdAsync(1, 0);
        Assert.True(Assert.Single(await inventory.ListPartsAsync(), part => part.Id == 1).NeedsReorder);
        Assert.Empty(await inventory.ListMovementsAsync(1));
    }

    private sealed class FixedClock(DateTimeOffset timestamp) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => timestamp;
    }

    private sealed class SqliteFixture : IAsyncDisposable
    {
        private readonly string path = Path.Combine(Path.GetTempPath(), $"RepairTwin-Threshold-{Guid.NewGuid():N}.sqlite");

        public RepairTwinDbContext Open() => new(RepairTwinDbContext.CreateOptions(path));

        public async ValueTask DisposeAsync()
        {
            await using var db = Open();
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            File.Delete(path);
        }
    }
}
