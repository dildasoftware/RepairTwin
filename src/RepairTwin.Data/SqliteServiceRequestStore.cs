using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class SqliteServiceRequestStore(RepairTwinDbContext db, int? intakeDeviceId = null) : IServiceRequestStore
{
    public Task<bool> DeviceExistsAsync(int deviceId, CancellationToken cancellationToken) =>
        intakeDeviceId is int allowedDeviceId && deviceId != allowedDeviceId
            ? Task.FromResult(false)
            : db.Devices.AnyAsync(device => device.Id == deviceId, cancellationToken);

    public Task<ServiceRequest?> FindAsync(int id, CancellationToken cancellationToken)
    {
        IQueryable<ServiceRequest> requests = db.ServiceRequests;
        if (intakeDeviceId is int allowedDeviceId)
        {
            requests = requests.Where(request => request.DeviceId == allowedDeviceId);
        }

        return requests.Include(request => request.History.OrderBy(change => change.Id)).Include(request => request.IntakeCondition)
            .SingleOrDefaultAsync(request => request.Id == id, cancellationToken);
    }

    public void Add(ServiceRequest request)
    {
        if (intakeDeviceId is int allowedDeviceId && request.DeviceId != allowedDeviceId)
        {
            throw new ServiceIntakeDeviceNotFoundException();
        }

        db.ServiceRequests.Add(request);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);

    public async Task<bool> HasUnapprovedLatestQuoteAsync(int requestId, CancellationToken cancellationToken)
    {
        var status = await db.ServiceQuotes.Where(quote => quote.WorkOrderId == requestId)
            .OrderByDescending(quote => quote.Version).Select(quote => (QuoteStatus?)quote.Status)
            .FirstOrDefaultAsync(cancellationToken);
        return status is QuoteStatus.AwaitingDecision or QuoteStatus.Rejected;
    }

    public Task<bool> HasOpenPartReservationsAsync(int requestId, CancellationToken cancellationToken) =>
        db.PartAllocations.AnyAsync(item => item.WorkOrderId == requestId && item.Reserved > 0, cancellationToken);

    public async Task ReleaseOpenReservationsForClosureAsync(int requestId, DateTimeOffset changedAt,
        CancellationToken cancellationToken)
    {
        var openReservations = await (from allocation in db.PartAllocations
                                      join part in db.StockParts on allocation.StockPartId equals part.Id
                                      where allocation.WorkOrderId == requestId && allocation.Reserved > 0
                                      orderby allocation.StockPartId
                                      select new { Allocation = allocation, Part = part }).ToListAsync(cancellationToken);
        foreach (var reservation in openReservations)
        {
            var quantity = reservation.Allocation.Reserved;
            reservation.Allocation.Apply(reservation.Part, PartMovementKind.Release, quantity);
            db.PartStockMovements.Add(new PartStockMovement(reservation.Part.Id, requestId, PartMovementKind.Release,
                quantity, changedAt));
        }
    }

    public Task<QualityCheck?> FindLatestQualityCheckAsync(int requestId, CancellationToken cancellationToken) =>
        db.QualityChecks.AsNoTracking().Where(check => check.ServiceRequestId == requestId)
            .OrderByDescending(check => check.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<T> InWriteTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await operation();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
