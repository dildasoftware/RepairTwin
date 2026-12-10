using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed record DeviceServiceEntry(ServiceRequest Request, ServiceWarranty? Warranty, bool CanLink);

public sealed record DeviceServiceHistory(ServiceRequest Current, ServiceWarranty? Warranty,
    WarrantyReturn? Return, List<DeviceServiceEntry> EarlierServices);

public sealed class ServiceHistoryWorkspace(RepairTwinDbContext db)
{
    public async Task<DeviceServiceHistory> LoadAsync(int requestId, CancellationToken cancellationToken = default)
    {
        var current = await FindRequestAsync(requestId, cancellationToken);
        var rows = await (from request in db.ServiceRequests.AsNoTracking().Include(item => item.History)
                          where request.DeviceId == current.DeviceId && request.Id != current.Id &&
                              (request.ReceivedAt < current.ReceivedAt ||
                               (request.ReceivedAt == current.ReceivedAt && request.Id < current.Id))
                          join warranty in db.ServiceWarranties.AsNoTracking() on request.Id equals warranty.ServiceRequestId into warranties
                          from warranty in warranties.DefaultIfEmpty()
                          orderby request.ReceivedAt descending, request.Id descending
                          select new { Request = request, Warranty = warranty }).ToListAsync(cancellationToken);
        var currentWarranty = await db.ServiceWarranties.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ServiceRequestId == requestId, cancellationToken);
        var warrantyReturn = await db.WarrantyReturns.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ServiceRequestId == requestId, cancellationToken);
        var canLink = warrantyReturn is null && WorkOrder.CanPlan(current.Status);
        return new DeviceServiceHistory(current, currentWarranty, warrantyReturn, rows.ConvertAll(row =>
            new DeviceServiceEntry(row.Request, row.Warranty, canLink && row.Warranty?.Covers(row.Request, current) == true)));
    }

    public async Task IssueWarrantyAsync(int requestId, DateOnly endsOn, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await FindRequestAsync(requestId, cancellationToken);
        if (await db.ServiceWarranties.AnyAsync(item => item.ServiceRequestId == requestId, cancellationToken))
        {
            throw new InvalidOperationException("Bu onarımın garanti kaydı zaten var.");
        }
        db.ServiceWarranties.Add(ServiceWarranty.Issue(request, endsOn));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task LinkReturnAsync(int requestId, int originalId, string note, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await FindRequestAsync(requestId, cancellationToken);
        var original = await FindRequestAsync(originalId, cancellationToken);
        var warranty = await db.ServiceWarranties.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ServiceRequestId == originalId, cancellationToken)
            ?? throw new InvalidOperationException("Önceki onarımın garanti kaydı bulunamadı.");
        if (await db.WarrantyReturns.AnyAsync(item => item.ServiceRequestId == requestId, cancellationToken))
        {
            throw new InvalidOperationException("Bu servis kaydı bir önceki onarıma zaten bağlandı.");
        }
        db.WarrantyReturns.Add(WarrantyReturn.Link(request, original, warranty, note));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<ServiceRequest> FindRequestAsync(int id, CancellationToken cancellationToken) =>
        await db.ServiceRequests.AsNoTracking().Include(request => request.History)
            .SingleOrDefaultAsync(request => request.Id == id, cancellationToken)
        ?? throw new InvalidOperationException("Servis kaydı bulunamadı.");
}
