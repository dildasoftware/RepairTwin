using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class QuoteWorkspace(RepairTwinDbContext db, TimeProvider clock)
{
    public Task<List<ServiceQuote>> ListAsync(int workOrderId, CancellationToken cancellationToken = default) =>
        db.ServiceQuotes.AsNoTracking().Where(quote => quote.WorkOrderId == workOrderId)
            .Include(quote => quote.Lines.OrderBy(line => line.Id))
            .OrderByDescending(quote => quote.Version).ToListAsync(cancellationToken);

    public Task<bool> IsWorkOrderOpenAsync(int workOrderId, CancellationToken cancellationToken = default) =>
        (from order in db.WorkOrders
         join request in db.ServiceRequests on order.ServiceRequestId equals request.Id
         where order.ServiceRequestId == workOrderId &&
            (request.Status == ServiceStatus.Received || request.Status == ServiceStatus.UnderInspection)
         select order.ServiceRequestId).AnyAsync(cancellationToken);

    public async Task<int> SubmitAsync(int workOrderId, int? expectedLatestVersion, IReadOnlyList<QuoteLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await RequireOpenWorkOrderAsync(workOrderId, cancellationToken);
        var latest = await LatestAsync(workOrderId, cancellationToken);
        if (latest?.Version != expectedLatestVersion)
        {
            throw new InvalidOperationException("Teklif sürümü değişti. Güncel teklifleri yeniden açın.");
        }
        if (latest?.Status == QuoteStatus.AwaitingDecision)
        {
            throw new InvalidOperationException("Yeni sürüm açmak için önce mevcut teklifin kararını kaydedin.");
        }

        var quote = ServiceQuote.Submit(workOrderId, (latest?.Version ?? 0) + 1, clock.GetUtcNow(), lines);
        db.ServiceQuotes.Add(quote);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return quote.Version;
    }

    public async Task RecordDecisionAsync(int workOrderId, int quoteId, bool approved, string? note,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await RequireOpenWorkOrderAsync(workOrderId, cancellationToken);
        var quote = await db.ServiceQuotes.SingleOrDefaultAsync(item =>
            item.WorkOrderId == workOrderId && item.Id == quoteId, cancellationToken)
            ?? throw new InvalidOperationException("Teklif bulunamadı.");
        quote.RecordDecision(approved, note, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private Task<ServiceQuote?> LatestAsync(int workOrderId, CancellationToken cancellationToken) =>
        db.ServiceQuotes.AsNoTracking().Where(item => item.WorkOrderId == workOrderId)
            .OrderByDescending(item => item.Version).FirstOrDefaultAsync(cancellationToken);

    private async Task RequireOpenWorkOrderAsync(int workOrderId, CancellationToken cancellationToken)
    {
        if (!await IsWorkOrderOpenAsync(workOrderId, cancellationToken))
        {
            throw new InvalidOperationException("Teklif işlemleri yalnızca açık iş emirlerinde yapılabilir.");
        }
    }
}
