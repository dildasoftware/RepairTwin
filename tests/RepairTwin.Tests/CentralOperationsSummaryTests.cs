using System.Net;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class CentralOperationsSummaryTests
{
    [PostgreSqlFact]
    public async Task SummaryMatchesTheBranchQueueWithoutDoubleCountingPriorRepairQuality()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var staff = Login(logins, "e1-staff-1-1");
        var otherStaff = Login(logins, "e1-staff-1-2");
        using var desk = Client(origin, staff);
        using var outside = Client(origin, otherStaff);
        using var technician = Client(origin, Login(logins, "e2-technician-1-1"));
        using var inspector = Client(origin, Login(logins, "e1-auditor-1-1"));
        Assert.Equal(0, (await desk.ReadOperationsSummaryAsync()).Total);
        Assert.Equal(0, (await outside.ReadOperationsSummaryAsync()).Total);
        var denied = await Assert.ThrowsAsync<HttpRequestException>(() => inspector.ReadOperationsSummaryAsync());
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var wrongScope = new CentralIntakeClient(origin, staff.CompanyId, otherStaff.BranchId, staff.Token);
        var misleadingScope = await Assert.ThrowsAsync<HttpRequestException>(() => wrongScope.ReadOperationsSummaryAsync());
        Assert.Equal(HttpStatusCode.Forbidden, misleadingScope.StatusCode);

        var tracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(staff.DeviceId, "Sentetik operasyon işi"));
        var closing = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(staff.DeviceId, "Sentetik operasyon iptali"));
        await outside.SubmitAcceptanceAsync(outside.PrepareAcceptance(otherStaff.DeviceId, "Diğer şube sentetik kabulü"));
        var arrived = await desk.ReadOperationsSummaryAsync();
        Assert.Equal((2, 2, 2), (arrived.Received, arrived.Open, arrived.Total));
        Assert.Single((await desk.ReadQueueAsync(limit: 1)).Items);
        Assert.Equal(1, (await outside.ReadOperationsSummaryAsync()).Received);
        await desk.CloseAsync(await desk.FindAsync(closing), ServiceStatus.Cancelled, "Sentetik kapanış kararı");
        var candidate = Assert.Single(await desk.ListWorkshopTechniciansAsync());
        await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(candidate.Id, WorkPriority.Normal), await desk.ReadWorkOrderAsync(tracking));
        await desk.StartInspectionAsync(await desk.FindAsync(tracking));
        await desk.SubmitQuoteAsync(tracking, new SubmitCentralQuote(null, [new QuoteLineInput(QuoteLineKind.Labor, "İşçilik", 1, 2500)]));
        var pricing = await desk.ReadOperationsSummaryAsync();
        Assert.Equal((1, 1, 1, 2), (pricing.UnderInspection, pricing.WaitingQuoteApproval, pricing.Open, pricing.Total));
        await desk.RecordQuoteDecisionAsync(tracking, 1, new RecordCentralQuoteDecision(true, CentralQuoteDecisionChannel.Phone, null));
        Assert.Equal(0, (await desk.ReadOperationsSummaryAsync()).WaitingQuoteApproval);

        await technician.CompleteRepairAsync(await technician.FindAsync(tracking), "İlk sentetik onarım");
        Assert.Equal(1, (await desk.ReadOperationsSummaryAsync()).WaitingQuality);
        await RecordQualityAsync(inspector, tracking, passed: false);
        Assert.Equal(1, (await desk.ReadOperationsSummaryAsync()).QualityFailed);
        await desk.ReturnForRepairAsync(await desk.FindAsync(tracking));
        var rework = await desk.ReadOperationsSummaryAsync();
        Assert.Equal((1, 0, 1, 2), (rework.Rework, rework.QualityFailed, rework.Open, rework.Total));
        Assert.Contains((await desk.ReadQueueAsync()).Items, item => item.TrackingNumber == tracking && item.Status == ServiceStatus.Rework);
        await technician.CompleteRepairAsync(await technician.FindAsync(tracking), "İkinci sentetik onarım");
        var secondRepair = await desk.ReadOperationsSummaryAsync();
        Assert.Equal((1, 0), (secondRepair.WaitingQuality, secondRepair.QualityFailed));
        await RecordQualityAsync(inspector, tracking, passed: true);
        Assert.Equal(1, (await desk.ReadOperationsSummaryAsync()).ReadyForDelivery);
        await desk.DeliverAsync(await desk.FindAsync(tracking));
        var settled = await desk.ReadOperationsSummaryAsync();
        Assert.Equal((0, 0, 1, 1, 2), (settled.Open, settled.ReadyForDelivery, settled.Delivered, settled.Cancelled, settled.Total));
        Assert.Equal(1, (await outside.ReadOperationsSummaryAsync()).Total);

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions
            WHERE role_code = 'intake_operator' AND permission_code = 'operations.read';
            """);
        var revoked = await Assert.ThrowsAsync<HttpRequestException>(() => desk.ReadOperationsSummaryAsync());
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        Assert.Equal(2, (await desk.ReadQueueAsync()).Items.Count);
    }

    private static async Task RecordQualityAsync(CentralIntakeClient inspector, string tracking, bool passed)
    {
        var current = await inspector.ReadQualityAsync(tracking);
        await inspector.RecordQualityAsync(tracking, new RecordCentralQualityCheck(current.RepairVersion, current.Checklist
            .Select(test => new QualityTestInput(test.Kind, passed || test.Kind != QualityTestKind.ReportedFault)).ToArray(),
            passed ? null : "Sentetik kalite bulgusu"));
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient Client(Uri origin, DemoBranchLogin login) =>
        new(origin, login.CompanyId, login.BranchId, login.Token);
}
