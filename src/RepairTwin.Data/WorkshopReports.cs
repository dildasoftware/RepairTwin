using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed record ReportCase(int Id, string TrackingNumber, string DeviceModel, FaultCategory? Category,
    int? PreviousId, string? PreviousTrackingNumber, string? Diagnosis, DateTimeOffset ReceivedAt);

public sealed record RepairEvidence(string TrackingNumber, string Description, string? Diagnosis, string? RepairNote);

public sealed record RecurrenceEvidence(RepairEvidence Current, RepairEvidence Previous);

public sealed record WorkshopReport(int OpenCount, int OverdueCount, int DeliveredCount,
    double? AverageDeliveryHours, List<ReportCase> Cases);

public sealed class WorkshopReports(RepairTwinDbContext db, TimeProvider clock)
{
    public async Task<WorkshopReport> BuildAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken = default)
    {
        if (from > through || through == DateOnly.MaxValue)
        {
            throw new ArgumentException("Geçerli bir başlangıç ve bitiş aralığı seçin.");
        }

        var zone = clock.LocalTimeZone;
        var start = ToUtc(from, zone);
        var end = ToUtc(through.AddDays(1), zone);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var statusChanges = db.Set<ServiceStatusChange>();
        var deliveries = statusChanges.Where(change => change.Status == ServiceStatus.Delivered);
        var openCount = await db.ServiceRequests.CountAsync(request => request.Status != ServiceStatus.Delivered &&
            request.Status != ServiceStatus.Cancelled && request.Status != ServiceStatus.Unrepairable, cancellationToken);
        var overdueCount = await (from order in db.WorkOrders
                                  join request in db.ServiceRequests on order.ServiceRequestId equals request.Id
                                  where order.TargetDate < today &&
                                      (request.Status == ServiceStatus.Received || request.Status == ServiceStatus.UnderInspection || request.Status == ServiceStatus.Rework)
                                  select request.Id).CountAsync(cancellationToken);
        var completed = await (from delivery in deliveries
                               where delivery.ChangedAt >= start && delivery.ChangedAt < end
                               join request in db.ServiceRequests on delivery.ServiceRequestId equals request.Id
                               select new { request.ReceivedAt, delivery.ChangedAt }).ToListAsync(cancellationToken);

        var historical = from delivery in deliveries
                         join prior in db.ServiceRequests on delivery.ServiceRequestId equals prior.Id
                         join priorOrder in db.WorkOrders on prior.Id equals priorOrder.ServiceRequestId
                         select new { prior.Id, prior.DeviceId, prior.ReceivedAt, priorOrder.Category, delivery.ChangedAt };

        var cases = await (from request in db.ServiceRequests.AsNoTracking()
                           where request.ReceivedAt >= start && request.ReceivedAt < end
                           join device in db.Devices on request.DeviceId equals device.Id
                           join order in db.WorkOrders on request.Id equals order.ServiceRequestId into orders
                           from order in orders.DefaultIfEmpty()
                           let prior = historical.Where(item => order.Category != null && item.DeviceId == request.DeviceId &&
                               item.Category == order.Category && item.ChangedAt <= request.ReceivedAt &&
                               (item.ReceivedAt < request.ReceivedAt || (item.ReceivedAt == request.ReceivedAt && item.Id < request.Id)))
                               .OrderByDescending(item => item.ChangedAt).ThenByDescending(item => item.Id)
                               .Select(item => (int?)item.Id).FirstOrDefault()
                           orderby request.ReceivedAt descending, request.Id descending
                           select new { Request = request, device.Model, Category = (FaultCategory?)order.Category,
                               order.Diagnosis, PreviousRequestId = prior }).ToListAsync(cancellationToken);

        return new WorkshopReport(openCount, overdueCount, completed.Count,
            completed.Count == 0 ? null : completed.Average(item => (item.ChangedAt - item.ReceivedAt).TotalHours),
            cases.ConvertAll(item => new ReportCase(item.Request.Id, item.Request.TrackingNumber, item.Model, item.Category, item.PreviousRequestId,
                item.PreviousRequestId is int id ? FormattableString.Invariant($"RT-{id:D6}") : null,
                item.Diagnosis, item.Request.ReceivedAt)));
    }

    public async Task<RecurrenceEvidence> LoadEvidenceAsync(int requestId, int previousId, CancellationToken cancellationToken = default)
    {
        var entries = await (from request in db.ServiceRequests.AsNoTracking()
                             join order in db.WorkOrders on request.Id equals order.ServiceRequestId
                             where (request.Id == requestId || request.Id == previousId) && order.Category != null
                             select new { Request = request, order.Category, order.Diagnosis }).ToListAsync(cancellationToken);
        var current = entries.SingleOrDefault(entry => entry.Request.Id == requestId);
        var previous = entries.SingleOrDefault(entry => entry.Request.Id == previousId);
        if (requestId == previousId || current is null || previous is null || current.Category != previous.Category ||
            current.Request.DeviceId != previous.Request.DeviceId ||
            (current.Request.ReceivedAt == previous.Request.ReceivedAt && previousId >= requestId) ||
            !await db.Set<ServiceStatusChange>().AnyAsync(change =>
                change.ServiceRequestId == previousId && change.Status == ServiceStatus.Delivered &&
                change.ChangedAt <= current.Request.ReceivedAt, cancellationToken))
        {
            throw new InvalidOperationException("Tekrar kaydı değişti. Raporu yenileyip kaynakları kontrol edin.");
        }

        return new RecurrenceEvidence(
            new RepairEvidence(current.Request.TrackingNumber, current.Request.FaultDescription, current.Diagnosis, current.Request.RepairNote),
            new RepairEvidence(previous.Request.TrackingNumber, previous.Request.FaultDescription, previous.Diagnosis, previous.Request.RepairNote));
    }

    private static DateTimeOffset ToUtc(DateOnly day, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone);
}
