using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed record IntakeListItem(
    string TrackingNumber, string CustomerName, string DeviceModel, ServiceStatus Status, DateTimeOffset ReceivedAt,
    string? TechnicianName, WorkPriority? Priority, DateOnly? TargetDate);

public sealed class IntakeWorkspace(RepairTwinDbContext db)
{
    public ServiceIntake Intake { get; } = new(new SqliteServiceRequestStore(db), TimeProvider.System);
    public ServiceReceiptWorkspace Receipts { get; } = new(db);
    public WorkshopWorkspace Workshop { get; } = new(db);

    public Task MigrateAsync(CancellationToken cancellationToken = default) =>
        db.Database.MigrateAsync(cancellationToken);

    public Task<List<Customer>> ListCustomersAsync(CancellationToken cancellationToken = default) =>
        db.Customers.AsNoTracking().OrderBy(customer => customer.Name).ToListAsync(cancellationToken);

    public Task<List<Device>> ListDevicesAsync(int customerId, CancellationToken cancellationToken = default) =>
        db.Devices.AsNoTracking().Where(device => device.CustomerId == customerId)
            .OrderBy(device => device.Model).ToListAsync(cancellationToken);

    public Task<Device?> FindDeviceAsync(int deviceId, CancellationToken cancellationToken = default) =>
        db.Devices.AsNoTracking().SingleOrDefaultAsync(device => device.Id == deviceId, cancellationToken);

    public async Task<List<IntakeListItem>> ListRequestsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await (from request in db.ServiceRequests.AsNoTracking()
                          join device in db.Devices on request.DeviceId equals device.Id
                          join customer in db.Customers on device.CustomerId equals customer.Id
                          join order in db.WorkOrders on request.Id equals order.ServiceRequestId into orders
                          from order in orders.DefaultIfEmpty()
                          join technician in db.Technicians on order.TechnicianId equals technician.Id into technicians
                          from technician in technicians.DefaultIfEmpty()
                          orderby request.Id descending
                          select new { Request = request, CustomerName = customer.Name, DeviceModel = device.Model,
                              TechnicianName = (string?)technician.Name, Priority = (WorkPriority?)order.Priority,
                              TargetDate = order.TargetDate })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => new IntakeListItem(
            row.Request.TrackingNumber, row.CustomerName, row.DeviceModel, row.Request.Status, row.Request.ReceivedAt,
            row.TechnicianName, row.Priority, row.TargetDate));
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

    public async Task UpdateDeviceAsync(int deviceId, string model, string? serialNumber, CancellationToken cancellationToken = default)
    {
        var device = await db.Devices.SingleOrDefaultAsync(item => item.Id == deviceId, cancellationToken)
            ?? throw new InvalidOperationException("Seçilen cihaz kaydı bulunamadı.");
        device.UpdateDetails(model, serialNumber);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteDeviceAsync(int deviceId, CancellationToken cancellationToken = default)
    {
        var deleted = await db.Devices
            .Where(device => device.Id == deviceId && !db.ServiceRequests.Any(request => request.DeviceId == device.Id))
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            var exists = await db.Devices.AnyAsync(device => device.Id == deviceId, cancellationToken);
            throw new InvalidOperationException(exists
                ? "Bu cihaza bağlı servis kaydı var. Cihaz silinemez."
                : "Seçilen cihaz kaydı bulunamadı.");
        }
    }
}
