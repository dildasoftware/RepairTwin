using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class PartInventoryWorkspace(RepairTwinDbContext db, TimeProvider clock)
{
    public Task<List<StockPart>> ListPartsAsync(CancellationToken cancellationToken = default) =>
        db.StockParts.AsNoTracking().OrderBy(part => part.Code).ToListAsync(cancellationToken);

    public Task<List<PartAllocation>> ListAllocationsAsync(int workOrderId, CancellationToken cancellationToken = default) =>
        db.PartAllocations.AsNoTracking().Where(allocation => allocation.WorkOrderId == workOrderId)
            .ToListAsync(cancellationToken);

    public Task<List<PartStockMovement>> ListMovementsAsync(int partId, CancellationToken cancellationToken = default) =>
        db.PartStockMovements.AsNoTracking().Where(movement => movement.StockPartId == partId)
            .OrderByDescending(movement => movement.Id).Take(100).ToListAsync(cancellationToken);

    public async Task<int> AddPartAsync(string code, string name, CancellationToken cancellationToken = default)
    {
        var part = new StockPart(code, name);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.StockParts.AnyAsync(existing => existing.Code == part.Code, cancellationToken))
        {
            throw new InvalidOperationException("Bu parça kodu zaten kullanılıyor.");
        }
        db.StockParts.Add(part);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return part.Id;
    }

    public async Task ReceiveAsync(int partId, int quantity, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var part = await LoadPartAsync(partId, cancellationToken);
        part.Receive(quantity);
        db.PartStockMovements.Add(new PartStockMovement(partId, null, PartMovementKind.Receipt, quantity, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SetReorderThresholdAsync(int partId, int? threshold, CancellationToken cancellationToken = default)
    {
        var part = await LoadPartAsync(partId, cancellationToken);
        part.SetReorderThreshold(threshold);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ApplyToWorkOrderAsync(int workOrderId, int partId, PartMovementKind kind, int quantity,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await new WorkshopWorkspace(db).IsWorkOrderOpenAsync(workOrderId, cancellationToken))
        {
            throw new InvalidOperationException("Parça hareketi yalnızca açık iş emirlerinde yapılabilir.");
        }
        if (kind == PartMovementKind.Consumption &&
            await new SqliteServiceRequestStore(db).HasUnapprovedLatestQuoteAsync(workOrderId, cancellationToken))
        {
            throw new InvalidOperationException("Parçayı kullanmadan önce son teklifin onayını kaydedin.");
        }
        var part = await LoadPartAsync(partId, cancellationToken);
        var allocation = await db.PartAllocations.SingleOrDefaultAsync(item => item.WorkOrderId == workOrderId &&
            item.StockPartId == partId, cancellationToken);
        if (allocation is null)
        {
            if (kind != PartMovementKind.Reservation)
            {
                throw new InvalidOperationException("Bu iş emrine daha önce parça ayrılmamış.");
            }
            allocation = new PartAllocation(workOrderId, partId);
            allocation.Apply(part, kind, quantity);
            db.PartAllocations.Add(allocation);
        }
        else
        {
            allocation.Apply(part, kind, quantity);
        }

        db.PartStockMovements.Add(new PartStockMovement(partId, workOrderId, kind, quantity, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<StockPart> LoadPartAsync(int partId, CancellationToken cancellationToken) =>
        await db.StockParts.SingleOrDefaultAsync(item => item.Id == partId, cancellationToken)
            ?? throw new InvalidOperationException("Parça bulunamadı.");
}
