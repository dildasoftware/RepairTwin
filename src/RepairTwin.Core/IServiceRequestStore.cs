namespace RepairTwin.Core;

public interface IServiceRequestStore
{
    Task<bool> DeviceExistsAsync(int deviceId, CancellationToken cancellationToken);
    Task<ServiceRequest?> FindAsync(int id, CancellationToken cancellationToken);
    void Add(ServiceRequest request);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<bool> HasUnapprovedLatestQuoteAsync(int requestId, CancellationToken cancellationToken);
    Task<T> InWriteTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken);
}
