using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed record IntakeListItem(
    string TrackingNumber, string CustomerName, string DeviceModel, ServiceStatus Status, DateTimeOffset ReceivedAt);

public sealed class IntakeWorkspace(RepairTwinDbContext db)
{
    public ServiceIntake Intake { get; } = new(new SqliteServiceRequestStore(db), TimeProvider.System);

    public Task MigrateAsync(CancellationToken cancellationToken = default) =>
        db.Database.MigrateAsync(cancellationToken);

    public Task<List<Customer>> ListCustomersAsync(CancellationToken cancellationToken = default) =>
        db.Customers.AsNoTracking().OrderBy(customer => customer.Name).ToListAsync(cancellationToken);

    public Task<List<Device>> ListDevicesAsync(int customerId, CancellationToken cancellationToken = default) =>
        db.Devices.AsNoTracking().Where(device => device.CustomerId == customerId)
            .OrderBy(device => device.Model).ToListAsync(cancellationToken);

    public async Task<List<IntakeListItem>> ListRequestsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await (from request in db.ServiceRequests.AsNoTracking()
                          join device in db.Devices on request.DeviceId equals device.Id
                          join customer in db.Customers on device.CustomerId equals customer.Id
                          orderby request.Id descending
                          select new { Request = request, CustomerName = customer.Name, DeviceModel = device.Model })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => new IntakeListItem(
            row.Request.TrackingNumber, row.CustomerName, row.DeviceModel, row.Request.Status, row.Request.ReceivedAt));
    }

    public async Task<int> AddCustomerAsync(string name, string? phone, CancellationToken cancellationToken = default)
    {
        var customer = new Customer(name, phone);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return customer.Id;
    }

    public async Task<int> AddDeviceAsync(int customerId, string model, string? serialNumber, CancellationToken cancellationToken = default)
    {
        var device = new Device(customerId, model, serialNumber);
        if (!await db.Customers.AnyAsync(customer => customer.Id == customerId, cancellationToken))
        {
            throw new InvalidOperationException("Seçilen müşteri kaydı bulunamadı.");
        }

        db.Devices.Add(device);
        await db.SaveChangesAsync(cancellationToken);
        return device.Id;
    }
}
