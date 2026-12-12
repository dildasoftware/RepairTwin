using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class ServiceReceiptTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AcceptanceUsesThePersistedCustomerDeviceAndCondition()
    {
        await using var database = new ReceiptDatabase();
        await database.InitializeAsync();
        var condition = new IntakeConditionInput(DeviceAppearance.VisibleDamage, "Şarj kablosu", "Köşede çizik");
        string trackingNumber;
        await using (var write = database.Open())
        {
            var deviceId = await SeedDeviceAsync(write);
            trackingNumber = await Intake(write, ReceivedAt)
                .RegisterAsync(new RegisterServiceRequest(deviceId, "Şarj olmuyor.", condition));
            await Intake(write, ReceivedAt.AddMinutes(5)).BeginInspectionAsync(trackingNumber);
        }

        await using var read = database.Open();
        var receipts = new ServiceReceiptWorkspace(read);
        var receipt = Assert.IsType<ServiceReceipt>(await receipts.LoadAsync($"  {trackingNumber.ToLowerInvariant()} ",
            ServiceReceiptKind.Acceptance));

        Assert.Equal(trackingNumber, receipt.TrackingNumber);
        Assert.Equal("Özge Örnek", receipt.CustomerName);
        Assert.Equal("Dizüstü Bilgisayar", receipt.DeviceModel);
        Assert.Equal("DEMO-Ç1", receipt.SerialNumber);
        Assert.Equal(ReceivedAt, receipt.ReceivedAt);
        Assert.Equal("Şarj olmuyor.", receipt.FaultDescription);
        Assert.Equal(condition, receipt.Condition);
        Assert.Null(receipt.Delivery);
        Assert.Null(await receipts.LoadAsync("RT-999999", ServiceReceiptKind.Acceptance));
        Assert.Null(await receipts.LoadAsync("Geçersiz", ServiceReceiptKind.Acceptance));
        Assert.Empty(read.ChangeTracker.Entries());
    }

    [Fact]
    public async Task DeliveryRequiresTheDeliveredStatusAndItsRecordedEvent()
    {
        await using var database = new ReceiptDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        var deviceId = await SeedDeviceAsync(db);
        var request = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Ekran açılmıyor.");
        await Intake(db, ReceivedAt.AddMinutes(5)).BeginInspectionAsync(request.TrackingNumber);
        await Intake(db, ReceivedAt.AddMinutes(10)).CompleteRepairAsync(request.TrackingNumber, "Kablo değişti.");

        var receipts = new ServiceReceiptWorkspace(db);
        Assert.Null(await receipts.LoadAsync(request.TrackingNumber, ServiceReceiptKind.Delivery));

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ServiceRequests SET Status = {(int)ServiceStatus.Delivered} WHERE Id = {request.Id}
            """);
        Assert.Null(await receipts.LoadAsync(request.TrackingNumber, ServiceReceiptKind.Delivery));

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ServiceRequests SET Status = {(int)ServiceStatus.Repaired} WHERE Id = {request.Id};
            INSERT INTO ServiceStatusChanges (ServiceRequestId, Status, ChangedAt)
            VALUES ({request.Id}, {(int)ServiceStatus.Delivered}, {ReceivedAt.AddMinutes(15).UtcTicks});
            """);
        Assert.Null(await receipts.LoadAsync(request.TrackingNumber, ServiceReceiptKind.Delivery));
    }

    [Fact]
    public async Task DeliveryOfAMigratedRecordKeepsItsNoteAndLeavesMissingQualityAndWarrantyEmpty()
    {
        await using var database = new ReceiptDatabase();
        await database.InitializeAsync("20261209155554_AddRepairNote");
        var deliveredAt = ReceivedAt.AddHours(1);
        await using (var old = database.Open())
        {
            await old.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Customers (Id, Name) VALUES (1, 'Eski Demo');
                INSERT INTO Devices (Id, CustomerId, Model) VALUES (1, 1, 'Eski cihaz');
                INSERT INTO ServiceRequests (Id, DeviceId, FaultDescription, ReceivedAt, Status, RepairNote)
                VALUES (1, 1, 'Ekran arızası', {ReceivedAt.UtcTicks}, 4, 'Kablo değişti');
                INSERT INTO ServiceStatusChanges (ServiceRequestId, Status, ChangedAt)
                VALUES (1, 1, {ReceivedAt.UtcTicks}), (1, 2, {ReceivedAt.AddMinutes(5).UtcTicks}),
                       (1, 3, {ReceivedAt.AddMinutes(10).UtcTicks}), (1, 4, {deliveredAt.UtcTicks});
                """);
        }

        await using var current = database.Open();
        await current.Database.MigrateAsync();
        var receipt = Assert.IsType<ServiceReceipt>(
            await new ServiceReceiptWorkspace(current).LoadAsync("RT-000001", ServiceReceiptKind.Delivery));
        var delivery = Assert.IsType<ServiceDeliveryReceipt>(receipt.Delivery);

        Assert.Equal(deliveredAt, delivery.DeliveredAt);
        Assert.Equal("Kablo değişti", delivery.RepairNote);
        Assert.Null(receipt.SerialNumber);
        Assert.Null(receipt.Condition);
        Assert.Null(delivery.Quality);
        Assert.Null(delivery.WarrantyEndsOn);
    }

    [Fact]
    public async Task DeliveryUsesTheLatestQualityOfItsLastRepairAndIncludesWarranty()
    {
        await using var database = new ReceiptDatabase();
        await database.InitializeAsync();
        var workAt = ReceivedAt.AddMinutes(20);
        var warrantyEndsOn = DateOnly.FromDateTime(workAt.AddDays(10).LocalDateTime);
        string trackingNumber;
        await using (var write = database.Open())
        {
            var deviceId = await SeedDeviceAsync(write);
            var request = await Intake(write, ReceivedAt).OpenAsync(deviceId, "Görüntü kesiliyor.");
            trackingNumber = request.TrackingNumber;
            var intake = Intake(write, workAt);
            var quality = new QualityWorkspace(write, new FixedClock(workAt));
            var tests = QualityChecklist.For(null);
            var passed = tests.Select(test => new QualityTestInput(test.Kind, true)).ToArray();
            var failed = tests.Select(test => new QualityTestInput(test.Kind, false)).ToArray();
            await intake.BeginInspectionAsync(trackingNumber);
            await intake.CompleteRepairAsync(trackingNumber, "İlk onarım notu.");
            var earlierRepair = request.History.Last(change => change.Status == ServiceStatus.Repaired).Id;
            await quality.RecordAsync(request.Id, failed, "İlk kontrol başarısız.");
            await quality.ReopenForRepairAsync(request.Id);
            await intake.CompleteRepairAsync(trackingNumber, "Son onarım notu.");
            await quality.RecordAsync(request.Id, passed, "İlk başarılı kontrol.");
            await quality.RecordAsync(request.Id, passed, "Son başarılı kontrol.");
            await intake.DeliverAsync(trackingNumber);
            await new ServiceHistoryWorkspace(write).IssueWarrantyAsync(request.Id, warrantyEndsOn);

            await write.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO QualityChecks (ServiceRequestId, RepairStatusChangeId, Passed, Note, CheckedAt)
                VALUES ({request.Id}, {earlierRepair}, 0, 'Sonradan aktarılan önceki kontrol', {workAt.UtcTicks})
                """);
        }

        await using var read = database.Open();
        var receipts = new ServiceReceiptWorkspace(read);
        var receipt = Assert.IsType<ServiceReceipt>(await receipts.LoadAsync(trackingNumber, ServiceReceiptKind.Delivery));
        var delivery = Assert.IsType<ServiceDeliveryReceipt>(receipt.Delivery);

        Assert.Equal(workAt, delivery.DeliveredAt);
        Assert.Equal("Son onarım notu.", delivery.RepairNote);
        Assert.Equal(new ServiceReceiptQuality(workAt, true, "Son başarılı kontrol."), delivery.Quality);
        Assert.Equal(warrantyEndsOn, delivery.WarrantyEndsOn);
        var acceptance = Assert.IsType<ServiceReceipt>(await receipts.LoadAsync(trackingNumber, ServiceReceiptKind.Acceptance));
        Assert.Null(acceptance.Delivery);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    private static async Task<int> SeedDeviceAsync(RepairTwinDbContext db)
    {
        var customer = new Customer("Özge Örnek");
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var device = new Device(customer.Id, "Dizüstü Bilgisayar", "DEMO-Ç1");
        db.Devices.Add(device);
        await db.SaveChangesAsync();
        return device.Id;
    }

    private static ServiceIntake Intake(RepairTwinDbContext db, DateTimeOffset now) =>
        new(new SqliteServiceRequestStore(db), new FixedClock(now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ReceiptDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=True");

        public async Task InitializeAsync(string? migration = null)
        {
            await connection.OpenAsync();
            await using var db = Open();
            await db.Database.MigrateAsync(migration);
        }

        public RepairTwinDbContext Open() =>
            new(new DbContextOptionsBuilder<RepairTwinDbContext>().UseSqlite(connection).Options);

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}
