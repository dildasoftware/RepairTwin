using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed record ReportCase(string TrackingNumber, string DeviceModel, FaultCategory? Category,
    string? PreviousTrackingNumber, string? Diagnosis, DateTimeOffset ReceivedAt);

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
        var openCount = await db.ServiceRequests.CountAsync(request => request.Status != ServiceStatus.Delivered, cancellationToken);
        var overdueCount = await (from order in db.WorkOrders
                                  join request in db.ServiceRequests on order.ServiceRequestId equals request.Id
                                  where order.TargetDate < today &&
                                      (request.Status == ServiceStatus.Received || request.Status == ServiceStatus.UnderInspection)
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
            cases.ConvertAll(item => new ReportCase(item.Request.TrackingNumber, item.Model, item.Category,
                item.PreviousRequestId is int id ? FormattableString.Invariant($"RT-{id:D6}") : null,
                item.Diagnosis, item.Request.ReceivedAt)));
    }

    private static DateTimeOffset ToUtc(DateOnly day, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone);
}
