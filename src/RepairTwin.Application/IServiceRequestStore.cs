using RepairTwin.Core;

namespace RepairTwin.Application;

public interface IServiceRequestStore
{
    Task<bool> DeviceExistsAsync(int deviceId, CancellationToken cancellationToken);
    Task<ServiceRequest?> FindAsync(int id, CancellationToken cancellationToken);
    void Add(ServiceRequest request);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<bool> HasUnapprovedLatestQuoteAsync(int requestId, CancellationToken cancellationToken);
    Task<bool> HasOpenPartReservationsAsync(int requestId, CancellationToken cancellationToken);
    Task ReleaseOpenReservationsForClosureAsync(int requestId, DateTimeOffset changedAt, CancellationToken cancellationToken);
    Task<QualityCheck?> FindLatestQualityCheckAsync(int requestId, CancellationToken cancellationToken);
    Task<T> InWriteTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken);
}
