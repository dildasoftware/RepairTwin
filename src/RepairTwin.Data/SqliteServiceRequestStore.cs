using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class SqliteServiceRequestStore(RepairTwinDbContext db) : IServiceRequestStore
{
    public Task<bool> DeviceExistsAsync(int deviceId, CancellationToken cancellationToken) =>
        db.Devices.AnyAsync(device => device.Id == deviceId, cancellationToken);

    public Task<ServiceRequest?> FindAsync(int id, CancellationToken cancellationToken) =>
        db.ServiceRequests.Include(request => request.History.OrderBy(change => change.Id))
            .SingleOrDefaultAsync(request => request.Id == id, cancellationToken);

    public void Add(ServiceRequest request) => db.ServiceRequests.Add(request);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}
