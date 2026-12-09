namespace RepairTwin.Core;

public interface IServiceRequestStore
{
    Task<bool> DeviceExistsAsync(int deviceId, CancellationToken cancellationToken);
    Task<ServiceRequest?> FindAsync(int id, CancellationToken cancellationToken);
    void Add(ServiceRequest request);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
