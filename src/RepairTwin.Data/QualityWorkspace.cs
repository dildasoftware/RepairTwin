using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed record QualityHistory(IReadOnlyList<ServiceStatusChange> Repairs, List<QualityCheck> Checks,
    IReadOnlyList<QualityTest> Tests, bool CanRecord, bool CanReopen);

public sealed class QualityWorkspace(RepairTwinDbContext db, TimeProvider clock)
{
    public Task<List<QualityCheck>> ListAsync(int requestId, CancellationToken cancellationToken = default) =>
        db.QualityChecks.AsNoTracking().Where(check => check.ServiceRequestId == requestId)
            .Include(check => check.Items).OrderByDescending(check => check.Id).ToListAsync(cancellationToken);

    public async Task<QualityHistory> LoadAsync(int requestId, CancellationToken cancellationToken = default)
    {
        var request = await FindRequestAsync(new SqliteServiceRequestStore(db), requestId, cancellationToken);
        var checks = await ListAsync(requestId, cancellationToken);
        var category = await FindCategoryAsync(requestId, cancellationToken);
        var failedCurrent = checks.FirstOrDefault() is { Passed: false } latest && request.IsCurrentRepairCheck(latest);
        return new QualityHistory(request.History.Where(change => change.Status == ServiceStatus.Repaired).ToList(),
            checks, QualityChecklist.For(category), request.Status == ServiceStatus.Repaired && !failedCurrent, failedCurrent);
    }

    public async Task RecordAsync(int requestId, IReadOnlyList<QualityTestInput> results, string? note,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var store = new SqliteServiceRequestStore(db);
        var request = await FindRequestAsync(store, requestId, cancellationToken);
        var latest = await store.FindLatestQualityCheckAsync(requestId, cancellationToken);
        var category = await FindCategoryAsync(requestId, cancellationToken);

        db.QualityChecks.Add(QualityCheck.Record(request, category, results, note, clock.GetUtcNow(), latest));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReopenForRepairAsync(int requestId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var store = new SqliteServiceRequestStore(db);
        var request = await FindRequestAsync(store, requestId, cancellationToken);
        var latest = await store.FindLatestQualityCheckAsync(requestId, cancellationToken);
        request.ReopenForRepair(latest, clock.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private Task<FaultCategory?> FindCategoryAsync(int requestId, CancellationToken cancellationToken) =>
        db.WorkOrders.Where(order => order.ServiceRequestId == requestId).Select(order => order.Category)
            .SingleOrDefaultAsync(cancellationToken);

    private static async Task<ServiceRequest> FindRequestAsync(SqliteServiceRequestStore store, int id,
        CancellationToken cancellationToken) => await store.FindAsync(id, cancellationToken)
        ?? throw new InvalidOperationException("Servis kaydı bulunamadı.");
}
