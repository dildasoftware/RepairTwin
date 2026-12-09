using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class QualityWorkspace(RepairTwinDbContext db, TimeProvider clock)
{
    public Task<List<QualityCheck>> ListAsync(int requestId, CancellationToken cancellationToken = default) =>
        db.QualityChecks.AsNoTracking().Where(check => check.ServiceRequestId == requestId)
            .OrderByDescending(check => check.Id).ToListAsync(cancellationToken);

    public Task<bool> CanRecordAsync(int requestId, CancellationToken cancellationToken = default) =>
        db.ServiceRequests.AnyAsync(request =>
            request.Id == requestId && request.Status == ServiceStatus.Repaired, cancellationToken);

    public async Task RecordAsync(int requestId, bool passed, string? note, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var store = new SqliteServiceRequestStore(db);
        var request = await store.FindAsync(requestId, cancellationToken)
            ?? throw new InvalidOperationException("Servis kaydı bulunamadı.");
        var latest = await store.FindLatestQualityCheckAsync(requestId, cancellationToken);

        db.QualityChecks.Add(QualityCheck.Record(request, passed, note, clock.GetUtcNow(), latest?.CheckedAt));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
