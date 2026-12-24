using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class ServiceIntakeTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset InspectedAt = ReceivedAt.AddMinutes(15);

    [Fact]
    public async Task RegistrationCommandReturnsPersistedTrackingNumberAndRejectsAnUnknownDevice()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        string trackingNumber;

        await using (var db = database.Open())
        {
            var intake = Intake(db, ReceivedAt);
            var condition = new IntakeConditionInput(DeviceAppearance.VisibleDamage, "Şarj cihazı", "Kasada çatlak");
            await Assert.ThrowsAsync<ServiceIntakeDeviceNotFoundException>(() =>
                intake.RegisterAsync(new RegisterServiceRequest(deviceId + 1, "Cihaz açılmıyor", condition)));
            trackingNumber = await intake.RegisterAsync(new RegisterServiceRequest(deviceId, "  Cihaz açılmıyor  ", condition));
        }

        await using var verify = database.Open();
        var request = Assert.IsType<ServiceRequest>(await Intake(verify, InspectedAt).FindAsync(trackingNumber));
        Assert.Equal("RT-000001", trackingNumber);
        Assert.Equal(deviceId, request.DeviceId);
        Assert.Equal("Cihaz açılmıyor", request.FaultDescription);
        Assert.Equal("Kasada çatlak", Assert.IsType<IntakeCondition>(request.IntakeCondition).Note);
        Assert.Equal(ServiceStatus.Received, request.Status);
        var firstStatus = Assert.Single(request.History);
        Assert.Equal(ServiceStatus.Received, firstStatus.Status);
        Assert.Equal(ReceivedAt, firstStatus.ChangedAt);
        Assert.Equal(1, await verify.ServiceRequests.CountAsync());
    }

    [Fact]
    public async Task IntakeConditionIsValidatedAndSavedOnlyForItsOwnServiceRequest()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        string withCondition;
        string withoutCondition;
        await using (var db = database.Open())
        {
            var intake = Intake(db, ReceivedAt);
            await Assert.ThrowsAsync<ArgumentException>(() => intake.OpenAsync(deviceId, "Açılmıyor", condition:
                new IntakeConditionInput(DeviceAppearance.VisibleDamage, "Şarj cihazı", " ")));
            Assert.Empty(await db.ServiceRequests.ToListAsync());

            var first = await intake.OpenAsync(deviceId, "Açılmıyor", condition:
                new IntakeConditionInput(DeviceAppearance.VisibleDamage, "  Şarj cihazı  ", "  Sol menteşede çatlak  "));
            var later = Intake(db, InspectedAt);
            await later.BeginInspectionAsync(first.TrackingNumber);
            var second = await later.OpenAsync(deviceId, "Şarj kesiliyor");
            withCondition = first.TrackingNumber;
            withoutCondition = second.TrackingNumber;
        }

        await using var verify = database.Open();
        var verifyIntake = Intake(verify, InspectedAt);
        var recorded = Assert.IsType<ServiceRequest>(await verifyIntake.FindAsync(withCondition));
        var condition = Assert.IsType<IntakeCondition>(recorded.IntakeCondition);
        Assert.Equal(recorded.Id, condition.ServiceRequestId);
        Assert.Equal(ServiceStatus.UnderInspection, recorded.Status);
        Assert.Equal(DeviceAppearance.VisibleDamage, condition.Appearance);
        Assert.Equal("Şarj cihazı", condition.Accessories);
        Assert.Equal("Sol menteşede çatlak", condition.Note);
        Assert.Null((await verifyIntake.FindAsync(withoutCondition))?.IntakeCondition);
    }

    [Fact]
    public async Task WarrantyReturnRequiresAnEarlierDeliveredRepairForTheSameDeviceWithinCoverage()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        var otherDeviceId = await database.SeedDeviceAsync();
        var deliveredAt = ReceivedAt.AddHours(2);
        var lastDay = DateOnly.FromDateTime(deliveredAt.AddDays(2).LocalDateTime);
        int originalId;
        int returnId;
        await using (var db = database.Open())
        {
            var original = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok.");
            originalId = original.Id;
            var histories = new ServiceHistoryWorkspace(db);
            await Assert.ThrowsAsync<InvalidOperationException>(() => histories.IssueWarrantyAsync(originalId, lastDay));
            await Intake(db, InspectedAt).BeginInspectionAsync(original.TrackingNumber);
            await Intake(db, InspectedAt.AddHours(1)).CompleteRepairAsync(original.TrackingNumber, "Kablo değişti.");
            await new QualityWorkspace(db, new FixedClock(deliveredAt)).RecordAsync(originalId, TestResults(), null);
            await Intake(db, deliveredAt).DeliverAsync(original.TrackingNumber);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => histories.IssueWarrantyAsync(originalId, lastDay.AddDays(-3)));
            // Teslim günüyle aynı gün biten garanti reddedilir.
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => histories.IssueWarrantyAsync(originalId,
                DateOnly.FromDateTime(deliveredAt.LocalDateTime)));
            await histories.IssueWarrantyAsync(originalId, lastDay);
            await Assert.ThrowsAsync<InvalidOperationException>(() => histories.IssueWarrantyAsync(originalId, lastDay));

            var beforeDelivery = await Intake(db, deliveredAt.AddMinutes(-1)).OpenAsync(deviceId, "Teslimden önce açılan kayıt.");
            var other = await Intake(db, deliveredAt.AddDays(2)).OpenAsync(otherDeviceId, "Başka cihaz.");
            var expired = await Intake(db, deliveredAt.AddDays(3)).OpenAsync(deviceId, "Süre dışı kayıt.");
            var returned = await Intake(db, deliveredAt.AddDays(2)).OpenAsync(deviceId, "Görüntü tekrar kesiliyor.");
            returnId = returned.Id;
            foreach (var invalidId in new[] { beforeDelivery.Id, other.Id, expired.Id, originalId })
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => histories.LinkReturnAsync(invalidId, originalId, "Deneme"));
            }
            await Assert.ThrowsAsync<ArgumentException>(() => histories.LinkReturnAsync(returnId, originalId, " "));
            var beforeLink = await histories.LoadAsync(returnId);
            var eligible = Assert.Single(beforeLink.EarlierServices, item => item.CanLink);
            Assert.Equal(originalId, eligible.Request.Id);
            Assert.DoesNotContain(beforeLink.EarlierServices, item => item.Request.Id == other.Id || item.Request.Id == expired.Id);
            await histories.LinkReturnAsync(returnId, originalId, "Bağlantı arızası doğrulandı.");
            await Assert.ThrowsAsync<InvalidOperationException>(() => histories.LinkReturnAsync(returnId, originalId, "İkinci bağlantı"));
        }

        await using var verify = database.Open();
        var history = await new ServiceHistoryWorkspace(verify).LoadAsync(returnId);
        var persisted = Assert.IsType<WarrantyReturn>(history.Return);
        Assert.Equal(originalId, persisted.OriginalServiceRequestId);
        Assert.Equal("Bağlantı arızası doğrulandı.", persisted.Note);
        Assert.Equal(lastDay, history.EarlierServices.Single(row => row.Request.Id == originalId).Warranty?.EndsOn);
        Assert.All(history.EarlierServices, item => Assert.False(item.CanLink));
    }

    [Fact]
    public async Task WorkshopReportCountsOnlyCompletedSameDeviceAndCategoryRepairsAsRepeats()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        var otherDeviceId = await database.SeedDeviceAsync();
        await using var db = database.Open();
        var workshop = new WorkshopWorkspace(db);
        var technician = await workshop.AddTechnicianAsync("Demo Teknisyen", null);
        var original = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok.");
        await workshop.SaveWorkOrderAsync(original.Id, technician, WorkPriority.Normal, null, "Kablo arızası", null, FaultCategory.Display);
        await Intake(db, InspectedAt).BeginInspectionAsync(original.TrackingNumber);
        await Intake(db, ReceivedAt.AddHours(2)).CompleteRepairAsync(original.TrackingNumber, "Kablo değişti.");
        await new QualityWorkspace(db, new FixedClock(ReceivedAt.AddHours(3))).RecordAsync(original.Id, TestResults(FaultCategory.Display), null);
        await Intake(db, ReceivedAt.AddHours(4)).DeliverAsync(original.TrackingNumber);

        var reopened = await Intake(db, ReceivedAt.AddDays(1)).OpenAsync(deviceId, "Aynı cihazda görüntü kesiliyor.");
        var otherCategory = await Intake(db, ReceivedAt.AddDays(1)).OpenAsync(deviceId, "Cihaz şarj almıyor.");
        var otherDevice = await Intake(db, ReceivedAt.AddDays(1)).OpenAsync(otherDeviceId, "Diğer cihazda görüntü yok.");
        var unclassified = await Intake(db, ReceivedAt.AddDays(1)).OpenAsync(deviceId, "Sınıflandırılmamış arıza.");
        var target = DateOnly.FromDateTime(reopened.ReceivedAt.LocalDateTime);
        await workshop.SaveWorkOrderAsync(reopened.Id, technician, WorkPriority.High, target, "Görüntü yolu", null, FaultCategory.Display);
        await workshop.SaveWorkOrderAsync(otherCategory.Id, technician, WorkPriority.Normal, null, null, null, FaultCategory.Power);
        await workshop.SaveWorkOrderAsync(otherDevice.Id, technician, WorkPriority.Normal, null, null, null, FaultCategory.Display);

        var reports = new WorkshopReports(db, new FixedClock(ReceivedAt.AddDays(2)));
        var range = await reports.BuildAsync(target.AddDays(-1), target);
        Assert.Equal((4, 1, 1), (range.OpenCount, range.OverdueCount, range.DeliveredCount));
        Assert.Equal(4, range.AverageDeliveryHours);
        Assert.Equal(5, range.Cases.Count);
        var repeat = Assert.Single(range.Cases, item => item.PreviousTrackingNumber is not null);
        Assert.Equal((reopened.TrackingNumber, original.TrackingNumber, FaultCategory.Display, "Görüntü yolu"),
            (repeat.TrackingNumber, repeat.PreviousTrackingNumber, repeat.Category, repeat.Diagnosis));
        Assert.Null(range.Cases.Single(item => item.TrackingNumber == unclassified.TrackingNumber).Category);
        var onTarget = await reports.BuildAsync(target, target);
        Assert.Equal(4, onTarget.Cases.Count);
        Assert.Equal(original.TrackingNumber, onTarget.Cases.Single(item => item.TrackingNumber == reopened.TrackingNumber).PreviousTrackingNumber);
        Assert.Equal(0, onTarget.DeliveredCount);
        Assert.Null(onTarget.AverageDeliveryHours);
        await Assert.ThrowsAsync<ArgumentException>(() => reports.BuildAsync(target, target.AddDays(-1)));

        var evidence = await reports.LoadEvidenceAsync(repeat.Id, original.Id);
        Assert.Equal("Görüntü yolu", evidence.Current.Diagnosis);
        Assert.Equal("Kablo değişti.", evidence.Previous.RepairNote);
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.LoadEvidenceAsync(otherCategory.Id, original.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.LoadEvidenceAsync(otherDevice.Id, original.Id));
    }

    [Fact]
    public async Task StockMovementsKeepBalancesAndPreventUsingAnotherOrdersReservation()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        int partId;
        int firstId;
        await using (var db = database.Open())
        {
            var intake = Intake(db, ReceivedAt);
            var first = await intake.OpenAsync(deviceId, "Birinci arıza");
            var second = await intake.OpenAsync(deviceId, "İkinci arıza");
            firstId = first.Id;
            var workshop = new WorkshopWorkspace(db);
            var technician = await workshop.AddTechnicianAsync("Demo Teknisyen", null);
            await workshop.SaveWorkOrderAsync(first.Id, technician, WorkPriority.Normal, null, null, null);
            await workshop.SaveWorkOrderAsync(second.Id, technician, WorkPriority.Normal, null, null, null);

            var inventory = new PartInventoryWorkspace(db, new FixedClock(InspectedAt));
            partId = await inventory.AddPartAsync(" kab-01 ", "Ekran kablosu");
            await Assert.ThrowsAsync<InvalidOperationException>(() => inventory.AddPartAsync("KAB-01", "Yinelenen"));
            await inventory.ReceiveAsync(partId, 5);
            await inventory.ApplyToWorkOrderAsync(first.Id, partId, PartMovementKind.Reservation, 4);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                inventory.ApplyToWorkOrderAsync(second.Id, partId, PartMovementKind.Reservation, 2));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                inventory.ApplyToWorkOrderAsync(second.Id, partId, PartMovementKind.Consumption, 1));

            var laterIntake = Intake(db, InspectedAt);
            await laterIntake.BeginInspectionAsync(first.TrackingNumber);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                laterIntake.CompleteRepairAsync(first.TrackingNumber, "Kablo değişti."));
            await inventory.ApplyToWorkOrderAsync(first.Id, partId, PartMovementKind.Consumption, 2);
            await inventory.ApplyToWorkOrderAsync(first.Id, partId, PartMovementKind.Return, 1);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                inventory.ApplyToWorkOrderAsync(first.Id, partId, PartMovementKind.Return, 2));
            await inventory.ApplyToWorkOrderAsync(first.Id, partId, PartMovementKind.Release, 2);
            Assert.True(await laterIntake.CompleteRepairAsync(first.TrackingNumber, "Kablo değişti."));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                inventory.ApplyToWorkOrderAsync(first.Id, partId, PartMovementKind.Reservation, 1));
        }

        await using var verify = database.Open();
        var reopened = new PartInventoryWorkspace(verify, new FixedClock(InspectedAt));
        var part = Assert.Single(await reopened.ListPartsAsync());
        Assert.Equal("KAB-01", part.Code);
        Assert.Equal((4, 0, 4), (part.OnHand, part.Reserved, part.Available));
        var allocation = Assert.Single(await reopened.ListAllocationsAsync(firstId));
        Assert.Equal((0, 1), (allocation.Reserved, allocation.Used));
        Assert.Equal(new[] { PartMovementKind.Release, PartMovementKind.Return, PartMovementKind.Consumption,
                PartMovementKind.Reservation, PartMovementKind.Receipt },
            (await reopened.ListMovementsAsync(partId)).Select(item => item.Kind));
    }

    [Fact]
    public async Task FailedChecklistReopensTheWorkshopAndRequiresASeparateRepairBeforeDelivery()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        var repairedAt = InspectedAt.AddMinutes(20);
        var checkedAt = repairedAt.AddMinutes(5);
        int requestId;
        await using (var db = database.Open())
        {
            var request = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok");
            requestId = request.Id;
            var workshop = new WorkshopWorkspace(db);
            var technician = await workshop.AddTechnicianAsync("Demo Teknisyen", null);
            await workshop.SaveWorkOrderAsync(requestId, technician, WorkPriority.High, null, "Görüntü yolu", null, FaultCategory.Display);
            var passed = TestResults(FaultCategory.Display);
            var failed = TestResults(FaultCategory.Display, QualityTestKind.DisplayStability);
            var quality = new QualityWorkspace(db, new FixedClock(checkedAt));
            await Assert.ThrowsAsync<InvalidOperationException>(() => quality.RecordAsync(request.Id, passed, null));
            await Intake(db, InspectedAt).BeginInspectionAsync(request.TrackingNumber);
            var intake = Intake(db, repairedAt);
            Assert.True(await intake.CompleteRepairAsync(request.TrackingNumber, "Kablo değişti."));
            await Assert.ThrowsAsync<InvalidOperationException>(() => intake.DeliverAsync(request.TrackingNumber));
            await Assert.ThrowsAsync<ArgumentException>(() => quality.RecordAsync(request.Id, passed[..2], null));
            await Assert.ThrowsAsync<ArgumentException>(() => quality.RecordAsync(request.Id, TestResults(FaultCategory.Power), null));
            await Assert.ThrowsAsync<ArgumentException>(() => quality.RecordAsync(request.Id, failed, " "));
            await quality.RecordAsync(request.Id, passed, "Ekran açıldı.");
            await Assert.ThrowsAsync<InvalidOperationException>(() => quality.ReopenForRepairAsync(request.Id));
            await quality.RecordAsync(request.Id, failed, "Uzun testte titreme görüldü.");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Intake(db, checkedAt).DeliverAsync(request.TrackingNumber));
            await Assert.ThrowsAsync<InvalidOperationException>(() => quality.RecordAsync(request.Id, passed, null));
            Assert.Equal(3, request.History.Count);

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                new QualityWorkspace(db, new FixedClock(checkedAt.AddMinutes(-1))).ReopenForRepairAsync(request.Id));
            await quality.ReopenForRepairAsync(request.Id);
            Assert.True(await workshop.IsWorkOrderOpenAsync(request.Id));
            Assert.Equal(ServiceStatus.Rework, request.Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => quality.ReopenForRepairAsync(request.Id));
            Assert.True(await Intake(db, checkedAt).CompleteRepairAsync(request.TrackingNumber, "Bağlantı sabitlendi."));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Intake(db, checkedAt).DeliverAsync(request.TrackingNumber));
            await new QualityWorkspace(db, new FixedClock(checkedAt.AddMinutes(1))).RecordAsync(request.Id, passed, "Görüntü sabit.");
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                Intake(db, checkedAt).DeliverAsync(request.TrackingNumber));
            Assert.True(await Intake(db, checkedAt.AddMinutes(2)).DeliverAsync(request.TrackingNumber));
            await Assert.ThrowsAsync<InvalidOperationException>(() => quality.RecordAsync(request.Id, failed, "Teslim sonrası."));
        }

        await using var read = database.Open();
        var checks = await new QualityWorkspace(read, new FixedClock(checkedAt)).ListAsync(requestId);
        Assert.Equal(new[] { true, false, true }, checks.Select(check => check.Passed));
        Assert.Equal("Uzun testte titreme görüldü.", checks[1].Note);
        Assert.Equal(QualityTestKind.DisplayStability, Assert.Single(checks[1].Items, item => !item.Passed).Kind);
        var history = await new QualityWorkspace(read, new FixedClock(checkedAt)).LoadAsync(requestId);
        Assert.Equal(new[] { "Kablo değişti.", "Bağlantı sabitlendi." }, history.Repairs.Select(repair => repair.RepairNote));
        Assert.Equal(history.Repairs[0].Id, checks[1].RepairStatusChangeId);
        Assert.Equal(history.Repairs[1].Id, checks[0].RepairStatusChangeId);
    }

    [Fact]
    public async Task QuoteVersionsRetainTheirLinesDecisionAndExactKurusTotals()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        var createdAt = InspectedAt.AddMinutes(10);
        int workOrderId;
        await using (var db = database.Open())
        {
            var request = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok");
            workOrderId = request.Id;
            var quotes = new QuoteWorkspace(db, new FixedClock(createdAt));
            QuoteLineInput[] lines = [new(QuoteLineKind.Part, "Ekran kablosu", 2, 19990), new(QuoteLineKind.Labor, "Montaj", 1, 12000)];
            await Assert.ThrowsAsync<InvalidOperationException>(() => quotes.SubmitAsync(workOrderId, null, lines));

            var workshop = new WorkshopWorkspace(db);
            var technicianId = await workshop.AddTechnicianAsync("Demo Teknisyen", null);
            await workshop.SaveWorkOrderAsync(workOrderId, technicianId, WorkPriority.Normal, null, null, null);
            await Assert.ThrowsAsync<ArgumentException>(() => quotes.SubmitAsync(workOrderId, null, []));
            Assert.Equal(1, await quotes.SubmitAsync(workOrderId, null, lines));

            var first = Assert.Single(await quotes.ListAsync(workOrderId));
            Assert.Equal(51980L, first.TotalMinor);
            await Assert.ThrowsAsync<InvalidOperationException>(() => quotes.SubmitAsync(workOrderId, 1, lines));
            await quotes.RecordDecisionAsync(workOrderId, first.Id, false, "  Fiyat revizesi istendi.  ");
            await Assert.ThrowsAsync<InvalidOperationException>(() => quotes.RecordDecisionAsync(workOrderId, first.Id, true, null));
            await Assert.ThrowsAsync<InvalidOperationException>(() => quotes.SubmitAsync(workOrderId, null, lines));
            Assert.Equal(2, await quotes.SubmitAsync(workOrderId, 1, [new(QuoteLineKind.Labor, "Montaj", 1, 11100)]));
            var revised = (await quotes.ListAsync(workOrderId))[0];
            await quotes.RecordDecisionAsync(workOrderId, revised.Id, true, "Telefonla onaylandı.");
        }

        await using var reopen = database.Open();
        var stored = await new QuoteWorkspace(reopen, new FixedClock(createdAt)).ListAsync(workOrderId);
        Assert.Collection(stored,
            second =>
            {
                Assert.Equal(2, second.Version);
                Assert.Equal(QuoteStatus.Approved, second.Status);
                Assert.Equal(11100L, second.TotalMinor);
                Assert.Equal("Telefonla onaylandı.", second.DecisionNote);
            },
            first =>
            {
                Assert.Equal(1, first.Version);
                Assert.Equal(QuoteStatus.Rejected, first.Status);
                Assert.Equal(createdAt, first.DecidedAt);
                Assert.Equal("Fiyat revizesi istendi.", first.DecisionNote);
                Assert.Equal(51980L, first.TotalMinor);
                Assert.Equal(2, first.Lines.Count);
            });
    }

    [Fact]
    public async Task LatestQuoteMustBeApprovedBeforeCompletingRepair()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        await using var db = database.Open();
        var intake = Intake(db, InspectedAt);
        var request = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok");
        var workshop = new WorkshopWorkspace(db);
        var technicianId = await workshop.AddTechnicianAsync("Demo Teknisyen", null);
        await workshop.SaveWorkOrderAsync(request.Id, technicianId, WorkPriority.Normal, null, null, null);
        await intake.BeginInspectionAsync(request.TrackingNumber);

        var quotes = new QuoteWorkspace(db, new FixedClock(InspectedAt));
        QuoteLineInput[] lines = [new(QuoteLineKind.Part, "Kablo", 1, 10000)];
        await quotes.SubmitAsync(request.Id, null, lines);
        var first = Assert.Single(await quotes.ListAsync(request.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => intake.CompleteRepairAsync(request.TrackingNumber, "Kablo değişti."));
        await quotes.RecordDecisionAsync(request.Id, first.Id, true, null);
        await quotes.SubmitAsync(request.Id, 1, lines);
        var latest = (await quotes.ListAsync(request.Id))[0];
        await quotes.RecordDecisionAsync(request.Id, latest.Id, false, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => intake.CompleteRepairAsync(request.TrackingNumber, "Kablo değişti."));
        Assert.Equal(ServiceStatus.UnderInspection, request.Status);
        Assert.Equal(2, request.History.Count);

        await quotes.SubmitAsync(request.Id, 2, lines);
        latest = (await quotes.ListAsync(request.Id))[0];
        await quotes.RecordDecisionAsync(request.Id, latest.Id, true, null);
        Assert.True(await intake.CompleteRepairAsync(request.TrackingNumber, "Kablo değişti."));
        Assert.Equal(ServiceStatus.Repaired, request.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => quotes.SubmitAsync(request.Id, 3, lines));
    }

    [Theory]
    [InlineData(0, 20L)]
    [InlineData(1, -1L)]
    [InlineData(10001, 1L)]
    public void QuoteRejectsOutOfRangeQuantitiesAndPrices(int quantity, long unitPriceMinor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ServiceQuote.Submit(1, 1, ReceivedAt,
            [new QuoteLineInput(QuoteLineKind.Part, "Kablo", quantity, unitPriceMinor)]));
    }

    [Fact]
    public async Task WorkOrderPersistsTechnicianPriorityAndDiagnosisInTheServiceList()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        var target = DateOnly.FromDateTime(ReceivedAt.LocalDateTime).AddDays(2);
        int requestId;
        int technicianId;
        await using (var db = database.Open())
        {
            requestId = (await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok")).Id;
            var workspace = new IntakeWorkspace(db);
            Assert.Null(Assert.Single(await workspace.ListRequestsAsync()).Priority);
            technicianId = await workspace.Workshop.AddTechnicianAsync("Demo Teknisyen", "Ekran onarımı");
            var workOrder = await workspace.Workshop.SaveWorkOrderAsync(requestId, technicianId, WorkPriority.High,
                target, " Ekran bağlantısı kontrol edilecek. ", expectedRevision: null);
            Assert.Equal(1, workOrder.Revision);
        }

        await using var reopened = database.Open();
        var workspaceAfterRestart = new IntakeWorkspace(reopened);
        var order = Assert.IsType<WorkOrder>(await workspaceAfterRestart.Workshop.FindWorkOrderAsync(requestId));
        var item = Assert.Single(await workspaceAfterRestart.ListRequestsAsync());
        Assert.Equal(technicianId, order.TechnicianId);
        Assert.Equal("Ekran bağlantısı kontrol edilecek.", order.Diagnosis);
        Assert.Equal("Demo Teknisyen", item.TechnicianName);
        Assert.Equal(WorkPriority.High, item.Priority);
        Assert.Equal(target, item.TargetDate);
    }

    [Fact]
    public async Task RejectsAnEarlyTargetAStaleUpdateAndChangesAfterRepair()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        var target = DateOnly.FromDateTime(ReceivedAt.LocalDateTime);
        await using var db = database.Open();
        var workspace = new IntakeWorkspace(db);
        var technicianId = await workspace.Workshop.AddTechnicianAsync("Demo Teknisyen", null);
        var intake = Intake(db, InspectedAt);
        var request = await Intake(db, ReceivedAt).OpenAsync(deviceId, "Görüntü yok");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            workspace.Workshop.SaveWorkOrderAsync(request.Id, technicianId, WorkPriority.Normal,
                target.AddDays(-1), null, expectedRevision: null));
        await workspace.Workshop.SaveWorkOrderAsync(request.Id, technicianId, WorkPriority.Normal,
            target, null, expectedRevision: null);
        await workspace.Workshop.SaveWorkOrderAsync(request.Id, technicianId, WorkPriority.Urgent,
            target, "Kablo denenecek.", expectedRevision: 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workspace.Workshop.SaveWorkOrderAsync(request.Id, technicianId, WorkPriority.High,
                target, "Eski kayıt", expectedRevision: 1));
        await intake.BeginInspectionAsync(request.TrackingNumber);
        await intake.CompleteRepairAsync(request.TrackingNumber, "Kablo değişti.");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workspace.Workshop.SaveWorkOrderAsync(request.Id, technicianId, WorkPriority.High,
                target, null, expectedRevision: 2));
        var order = Assert.IsType<WorkOrder>(await workspace.Workshop.FindWorkOrderAsync(request.Id));
        Assert.Equal(2, order.Revision);
        Assert.Equal(WorkPriority.Urgent, order.Priority);
    }

    [Fact]
    public void OnlyUnrepairedJobsWithAPastTargetAreOverdue()
    {
        var today = DateOnly.FromDateTime(ReceivedAt.LocalDateTime);
        Assert.True(WorkOrder.IsOverdue(ServiceStatus.UnderInspection, today.AddDays(-1), today));
        Assert.False(WorkOrder.IsOverdue(ServiceStatus.Received, today, today));
        Assert.False(WorkOrder.IsOverdue(ServiceStatus.Received, null, today));
        Assert.False(WorkOrder.IsOverdue(ServiceStatus.Repaired, today.AddDays(-1), today));
        Assert.False(WorkOrder.IsOverdue(ServiceStatus.Delivered, today.AddDays(-1), today));
    }

    [Fact]
    public async Task ExistingIntakeCanBeMigratedRepairedAndDeliveredWithoutLosingItsHistory()
    {
        await using var database = new TestDatabase();
        const string trackingNumber = "RT-000001";
        await using (var original = database.Open())
        {
            await original.Database.MigrateAsync("20261209152941_InitialServiceIntake");
            await original.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Customers (Id, Name) VALUES (1, 'Demo');
                INSERT INTO Devices (Id, CustomerId, Model) VALUES (1, 1, 'Demo cihaz');
                INSERT INTO ServiceRequests (Id, DeviceId, FaultDescription, ReceivedAt, Status)
                VALUES (1, 1, 'Görüntü yok', {ReceivedAt.UtcTicks}, 2);
                INSERT INTO ServiceStatusChanges (ServiceRequestId, Status, ChangedAt)
                VALUES (1, 1, {ReceivedAt.UtcTicks}), (1, 2, {InspectedAt.UtcTicks});
                """);
        }

        var repairedAt = InspectedAt.AddMinutes(20);
        await using (var repair = database.Open())
        {
            await repair.Database.MigrateAsync();
            var intake = Intake(repair, repairedAt);
            await Assert.ThrowsAsync<InvalidOperationException>(() => intake.DeliverAsync(trackingNumber));
            await Assert.ThrowsAsync<ArgumentException>(() => intake.CompleteRepairAsync(trackingNumber, " "));
            Assert.True(await intake.CompleteRepairAsync(trackingNumber, "  Ekran kablosu değiştirildi.  "));
        }

        await using (var deliver = database.Open())
        {
            await new QualityWorkspace(deliver, new FixedClock(repairedAt.AddMinutes(5)))
                .RecordAsync(1, TestResults(), "Demo kalite kontrolü.");
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Intake(deliver, InspectedAt).DeliverAsync(trackingNumber));
            Assert.True(await Intake(deliver, repairedAt.AddMinutes(10)).DeliverAsync(trackingNumber));
        }

        await using var verify = database.Open();
        var request = Assert.IsType<ServiceRequest>(await Intake(verify, repairedAt).FindAsync(trackingNumber));
        Assert.Equal(ServiceStatus.Delivered, request.Status);
        Assert.Equal("Ekran kablosu değiştirildi.", request.RepairNote);
        Assert.Equal(new[] { ServiceStatus.Received, ServiceStatus.UnderInspection, ServiceStatus.Repaired, ServiceStatus.Delivered },
            request.History.Select(change => change.Status));
    }

    [Fact]
    public async Task ExistingQualityResultsStayAttachedToTheOriginalRepairAfterMigration()
    {
        await using var database = new TestDatabase();
        var repairedAt = InspectedAt.AddMinutes(10);
        var checkedAt = repairedAt.AddMinutes(5);
        await using (var old = database.Open())
        {
            await old.Database.MigrateAsync("20261209223007_AddWarrantiesAndFaultCategories");
            await old.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Customers (Id, Name) VALUES (1, 'Demo');
                INSERT INTO Devices (Id, CustomerId, Model) VALUES (1, 1, 'Demo cihaz');
                INSERT INTO ServiceRequests (Id, DeviceId, FaultDescription, ReceivedAt, Status, RepairNote)
                VALUES (1, 1, 'Görüntü yok', {ReceivedAt.UtcTicks}, 3, 'Kablo takıldı'),
                       (2, 1, 'Görüntü kesilmesi', {ReceivedAt.UtcTicks}, 3, 'Bağlantı düzeltildi');
                INSERT INTO ServiceStatusChanges (Id, ServiceRequestId, Status, ChangedAt)
                VALUES (1, 1, 1, {ReceivedAt.UtcTicks}), (2, 1, 2, {InspectedAt.UtcTicks}), (3, 1, 3, {repairedAt.UtcTicks}),
                       (4, 2, 1, {ReceivedAt.UtcTicks}), (5, 2, 2, {InspectedAt.UtcTicks}), (6, 2, 3, {repairedAt.UtcTicks});
                INSERT INTO QualityChecks (ServiceRequestId, Passed, Note, CheckedAt)
                VALUES (1, 1, 'Görüntü testi geçti', {checkedAt.UtcTicks}), (2, 0, 'Kesinti tekrarlandı', {checkedAt.UtcTicks});
                """);
        }

        await using var upgraded = database.Open();
        await upgraded.Database.MigrateAsync();
        var workspace = new QualityWorkspace(upgraded, new FixedClock(checkedAt));
        var ready = await workspace.LoadAsync(1);
        Assert.Equal("Kablo takıldı", Assert.Single(ready.Repairs).RepairNote);
        var check = Assert.Single(ready.Checks);
        Assert.Equal(3, check.RepairStatusChangeId);
        Assert.Empty(check.Items);
        Assert.True(await Intake(upgraded, checkedAt).DeliverAsync("RT-000001"));

        var failed = await workspace.LoadAsync(2);
        Assert.True(failed.CanReopen);
        Assert.Equal(6, Assert.Single(failed.Checks).RepairStatusChangeId);
        await workspace.ReopenForRepairAsync(2);
        Assert.Equal(ServiceStatus.Rework, (await Intake(upgraded, checkedAt).FindAsync("RT-000002"))?.Status);
    }

    [Fact]
    public async Task DeviceCanBeEditedAndDeletedWithoutDeletingItsCustomer()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        int customerId;
        await using (var edit = database.Open())
        {
            var workspace = new IntakeWorkspace(edit);
            customerId = (await workspace.FindDeviceAsync(deviceId))!.CustomerId;
            await workspace.UpdateDeviceAsync(deviceId, "  Güncel model  ", "  SER-004  ");
            await Assert.ThrowsAsync<ArgumentException>(() =>
                workspace.UpdateDeviceAsync(deviceId, "Kaydedilmemeli", new string('x', Device.SerialNumberLimit + 1)));
        }

        await using (var delete = database.Open())
        {
            var workspace = new IntakeWorkspace(delete);
            var updated = Assert.Single(await workspace.ListDevicesAsync(customerId));
            Assert.Equal("Güncel model", updated.Model);
            Assert.Equal("SER-004", updated.SerialNumber);
            await workspace.DeleteDeviceAsync(deviceId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.DeleteDeviceAsync(deviceId));
        }

        await using var verify = database.Open();
        Assert.Empty(await verify.Devices.ToListAsync());
        Assert.True(await verify.Customers.AnyAsync(customer => customer.Id == customerId));
    }

    [Fact]
    public async Task DeletingADeviceWithARequestKeepsStatusHistoryAndExplainsWhy()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        string number;
        await using (var open = database.Open())
        {
            number = (await Intake(open, ReceivedAt).OpenAsync(deviceId, "Deneme")).TrackingNumber;
            Assert.True(await Intake(open, InspectedAt).BeginInspectionAsync(number));
        }

        await using (var delete = database.Open())
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => new IntakeWorkspace(delete).DeleteDeviceAsync(deviceId));
            Assert.Contains("bağlı servis kaydı", error.Message);
        }

        await using var verify = database.Open();
        Assert.True(await verify.Devices.AnyAsync(device => device.Id == deviceId));
        var request = Assert.IsType<ServiceRequest>(await Intake(verify, InspectedAt).FindAsync(number));
        Assert.Equal(2, request.History.Count);
    }

    [Fact]
    public async Task WorkspaceListsOnlyTheSelectedCustomersDevicesAndShowsIntakeDetails()
    {
        await using var database = new TestDatabase();
        await using var db = database.Open();
        var workspace = new IntakeWorkspace(db);
        await workspace.MigrateAsync();

        var firstCustomerId = await workspace.AddCustomerAsync("Demo Müşteri A", null);
        var secondCustomerId = await workspace.AddCustomerAsync("Demo Müşteri B", null);
        var firstDeviceId = await workspace.AddDeviceAsync(firstCustomerId, "Demo Cihaz A", "DEMO-001");
        await workspace.AddDeviceAsync(secondCustomerId, "Demo Cihaz B", null);

        Assert.Equal(firstDeviceId, Assert.Single(await workspace.ListDevicesAsync(firstCustomerId)).Id);
        Assert.Equal(2, (await workspace.ListCustomersAsync()).Count);
        var request = await workspace.Intake.OpenAsync(firstDeviceId, "Açılmıyor");
        Assert.True(await workspace.Intake.BeginInspectionAsync(request.TrackingNumber));

        await using var reread = database.Open();
        var row = Assert.Single(await new IntakeWorkspace(reread).ListRequestsAsync());
        Assert.Equal(request.TrackingNumber, row.TrackingNumber);
        Assert.Equal("Demo Müşteri A", row.CustomerName);
        Assert.Equal("Demo Cihaz A", row.DeviceModel);
        Assert.Equal(ServiceStatus.UnderInspection, row.Status);
    }

    [Fact]
    public async Task IntakeAndInspectionSurviveReopeningTheDatabase()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        string trackingNumber;

        await using (var db = database.Open())
        {
            var request = await Intake(db, ReceivedAt).OpenAsync(deviceId, "  Ekran açılmıyor.  ");
            trackingNumber = request.TrackingNumber;
            Assert.Equal("RT-000001", trackingNumber);
            Assert.Equal(ServiceStatus.Received, request.Status);
            Assert.Single(request.History);
        }

        await using (var db = database.Open())
        {
            Assert.True(await Intake(db, InspectedAt).BeginInspectionAsync(" rt-000001 "));
        }

        await using (var db = database.Open())
        {
            var request = Assert.IsType<ServiceRequest>(await Intake(db, InspectedAt).FindAsync(trackingNumber));
            Assert.Equal(deviceId, request.DeviceId);
            Assert.Equal("Ekran açılmıyor.", request.FaultDescription);
            Assert.Equal(ServiceStatus.UnderInspection, request.Status);
            Assert.Collection(request.History,
                received =>
                {
                    Assert.Equal(ServiceStatus.Received, received.Status);
                    Assert.Equal(ReceivedAt, received.ChangedAt);
                },
                inspected =>
                {
                    Assert.Equal(ServiceStatus.UnderInspection, inspected.Status);
                    Assert.Equal(InspectedAt, inspected.ChangedAt);
                });
        }
    }

    [Fact]
    public async Task InvalidIntakeDoesNotCreateARequest()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        await using var db = database.Open();
        var intake = Intake(db, ReceivedAt);

        await Assert.ThrowsAsync<ArgumentException>(() => intake.OpenAsync(deviceId, "  "));
        await Assert.ThrowsAsync<ArgumentException>(() => intake.OpenAsync(deviceId, new string('x', ServiceRequest.DescriptionLimit + 1)));
        await Assert.ThrowsAsync<ServiceIntakeDeviceNotFoundException>(() => intake.OpenAsync(deviceId + 1, "Açılmıyor"));
        Assert.Empty(await db.ServiceRequests.ToListAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("RT-")]
    [InlineData("RT--1")]
    [InlineData("RT-000000")]
    [InlineData("RT-999999")]
    public async Task InvalidOrMissingTrackingNumberDoesNotSelectARequest(string? number)
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        await using var db = database.Open();
        var intake = Intake(db, ReceivedAt);
        await intake.OpenAsync(deviceId, "Açılmıyor");

        Assert.Null(await intake.FindAsync(number));
        Assert.False(await intake.BeginInspectionAsync(number));
    }

    [Fact]
    public void InvalidInspectionLeavesTheStatusAndHistoryIntact()
    {
        var request = ServiceRequest.Receive(1, "Açılmıyor", ReceivedAt);
        Assert.Throws<ArgumentOutOfRangeException>(() => request.BeginInspection(ReceivedAt.AddSeconds(-1)));
        Assert.Equal(ServiceStatus.Received, request.Status);
        Assert.Single(request.History);

        request.BeginInspection(InspectedAt);
        Assert.Throws<InvalidOperationException>(() => request.BeginInspection(InspectedAt.AddSeconds(1)));
        Assert.Equal(ServiceStatus.UnderInspection, request.Status);
        Assert.Equal(2, request.History.Count);
    }

    [Fact]
    public async Task AStaleInspectionLeavesOnlyOnePersistedChange()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        await using var firstDb = database.Open();
        await using var secondDb = database.Open();
        var request = await Intake(firstDb, ReceivedAt).OpenAsync(deviceId, "Açılmıyor");
        var secondIntake = Intake(secondDb, InspectedAt);
        Assert.NotNull(await secondIntake.FindAsync(request.TrackingNumber));

        Assert.True(await Intake(firstDb, InspectedAt).BeginInspectionAsync(request.TrackingNumber));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondIntake.BeginInspectionAsync(request.TrackingNumber));

        await using var rereadDb = database.Open();
        var persisted = Assert.IsType<ServiceRequest>(await Intake(rereadDb, InspectedAt).FindAsync(request.TrackingNumber));
        Assert.Equal(ServiceStatus.UnderInspection, persisted.Status);
        Assert.Equal(2, persisted.History.Count);
    }

    [Fact]
    public async Task DatabaseRejectsDeletingADeviceWithAnIntake()
    {
        await using var database = new TestDatabase();
        var deviceId = await database.SeedDeviceAsync();
        await using (var db = database.Open())
        {
            await Intake(db, ReceivedAt).OpenAsync(deviceId, "Açılmıyor");
        }

        await using var deletionDb = database.Open();
        deletionDb.Devices.Remove(await deletionDb.Devices.SingleAsync());
        await Assert.ThrowsAsync<DbUpdateException>(() => deletionDb.SaveChangesAsync());
    }

    private static ServiceIntake Intake(RepairTwinDbContext db, DateTimeOffset now) =>
        new(new SqliteServiceRequestStore(db), new FixedClock(now));

    private static QualityTestInput[] TestResults(FaultCategory? category = null, QualityTestKind? failed = null) =>
        QualityChecklist.For(category).Select(test => new QualityTestInput(test.Kind, test.Kind != failed)).ToArray();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly string path = Path.Combine(Path.GetTempPath(), $"RepairTwin-{Guid.NewGuid():N}.sqlite");

        public RepairTwinDbContext Open() => new(RepairTwinDbContext.CreateOptions(path));

        public async Task<int> SeedDeviceAsync()
        {
            await using var db = Open();
            await db.Database.MigrateAsync();

            var customer = new Customer("Demo Müşteri");
            db.Customers.Add(customer);
            await db.SaveChangesAsync();

            var device = new Device(customer.Id, "Demo cihaz");
            db.Devices.Add(device);
            await db.SaveChangesAsync();
            return device.Id;
        }

        public async ValueTask DisposeAsync()
        {
            await using var db = Open();
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            File.Delete(path);
        }
    }
}
