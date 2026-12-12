using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class ServiceClosureMigrationTests
{
    [Fact]
    public async Task AddsClosureReasonWithoutRewritingAnExistingAcceptance()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<RepairTwinDbContext>().UseSqlite(connection).Options;
        var received = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);
        await using (var previous = new RepairTwinDbContext(options))
        {
            await previous.Database.MigrateAsync("20261210112636_RecordIntakeCondition");
            await previous.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Customers (Id, Name) VALUES (1, 'Eski demo');
                INSERT INTO Devices (Id, CustomerId, Model) VALUES (1, 1, 'Eski cihaz');
                INSERT INTO ServiceRequests (Id, DeviceId, FaultDescription, ReceivedAt, Status)
                VALUES (1, 1, 'Ekran arızası', {received.UtcTicks}, 1);
                INSERT INTO ServiceStatusChanges (Id, ServiceRequestId, Status, ChangedAt)
                VALUES (20, 1, 1, {received.UtcTicks});
                """);
        }

        await using (var upgraded = new RepairTwinDbContext(options))
        {
            await upgraded.Database.MigrateAsync();
            var intake = new ServiceIntake(new SqliteServiceRequestStore(upgraded), new FixedClock(received.AddHours(1)));
            var before = Assert.IsType<ServiceRequest>(await intake.FindAsync("RT-000001"));
            Assert.Equal(ServiceStatus.Received, before.Status);
            var original = Assert.Single(before.History);
            Assert.Equal(20, original.Id);
            Assert.Equal(received, original.ChangedAt);
            Assert.Null(original.ClosureReason);
            Assert.True(await intake.CloseAsync("RT-000001", original.Id, ServiceStatus.Cancelled, "Müşteri talebi"));
        }

        await using (var reopened = new RepairTwinDbContext(options))
        {
            var after = Assert.IsType<ServiceRequest>(await new IntakeWorkspace(reopened).Intake.FindAsync("RT-000001"));
            Assert.Equal("Ekran arızası", after.FaultDescription);
            Assert.Equal(ServiceStatus.Cancelled, after.Status);
            Assert.Collection(after.History, first => Assert.Equal(20, first.Id), last => Assert.Equal("Müşteri talebi", last.ClosureReason));
        }

        await using var integrity = connection.CreateCommand();
        integrity.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", await integrity.ExecuteScalarAsync());
        integrity.CommandText = "PRAGMA foreign_key_check";
        await using var issues = await integrity.ExecuteReaderAsync();
        Assert.False(await issues.ReadAsync());
    }

    private sealed class FixedClock(DateTimeOffset timestamp) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => timestamp;
    }
}
