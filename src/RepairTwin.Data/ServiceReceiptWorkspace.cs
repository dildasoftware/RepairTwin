using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class ServiceReceiptWorkspace(RepairTwinDbContext db)
{
    public async Task<ServiceReceipt?> LoadAsync(string? trackingNumber, ServiceReceiptKind kind,
        CancellationToken cancellationToken = default)
    {
        if (kind is not (ServiceReceiptKind.Acceptance or ServiceReceiptKind.Delivery))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return null;
        }

        var includeDelivery = kind == ServiceReceiptKind.Delivery;
        var history = db.Set<ServiceStatusChange>().Where(change => includeDelivery && change.ServiceRequestId == id);
        var deliveries = history.Where(change => change.Status == ServiceStatus.Delivered)
            .OrderByDescending(change => change.Id).Take(1);
        var repairs = history.Where(change => change.Status == ServiceStatus.Repaired)
            .OrderByDescending(change => change.Id).Take(1);
        var latestRepairIds = repairs.Select(repair => repair.Id);
        var qualityChecks = db.QualityChecks
            .Where(check => check.ServiceRequestId == id && check.RepairStatusChangeId.HasValue &&
                latestRepairIds.Contains(check.RepairStatusChangeId.Value))
            .OrderByDescending(check => check.CheckedAt).ThenByDescending(check => check.Id).Take(1);
        var warranties = db.ServiceWarranties.Where(warranty => includeDelivery && warranty.ServiceRequestId == id);

        var row = await (from request in db.ServiceRequests.AsNoTracking()
                         where request.Id == id
                         join device in db.Devices on request.DeviceId equals device.Id
                         join customer in db.Customers on device.CustomerId equals customer.Id
                         join delivery in deliveries on request.Id equals delivery.ServiceRequestId into deliveryRows
                         from delivery in deliveryRows.DefaultIfEmpty()
                         join repair in repairs on request.Id equals repair.ServiceRequestId into repairRows
                         from repair in repairRows.DefaultIfEmpty()
                         join check in qualityChecks on request.Id equals check.ServiceRequestId into checkRows
                         from check in checkRows.DefaultIfEmpty()
                         join warranty in warranties on request.Id equals warranty.ServiceRequestId into warrantyRows
                         from warranty in warrantyRows.DefaultIfEmpty()
                         where !includeDelivery || (request.Status == ServiceStatus.Delivered && delivery != null)
                         select new
                         {
                             request.ReceivedAt, request.FaultDescription, Condition = request.IntakeCondition,
                             CustomerName = customer.Name, DeviceModel = device.Model, device.SerialNumber,
                             Delivery = delivery, Repair = repair, Quality = check, Warranty = warranty
                         }).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var condition = row.Condition is { } recordedCondition
            ? new IntakeConditionInput(recordedCondition.Appearance, recordedCondition.Accessories, recordedCondition.Note)
            : null;
        var quality = row.Quality is { } recordedCheck
            ? new ServiceReceiptQuality(recordedCheck.CheckedAt, recordedCheck.Passed, recordedCheck.Note)
            : null;
        var deliveryReceipt = row.Delivery is { } recordedDelivery
            ? new ServiceDeliveryReceipt(recordedDelivery.ChangedAt, row.Repair?.RepairNote, quality, row.Warranty?.EndsOn)
            : null;

        return new ServiceReceipt(ServiceRequest.FormatTrackingNumber(id), row.CustomerName, row.DeviceModel, row.SerialNumber,
            row.ReceivedAt, row.FaultDescription, condition, deliveryReceipt);
    }
}
