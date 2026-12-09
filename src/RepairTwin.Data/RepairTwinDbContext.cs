using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class RepairTwinDbContext(DbContextOptions<RepairTwinDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();

    public static DbContextOptions<RepairTwinDbContext> CreateOptions(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true
        };

        return new DbContextOptionsBuilder<RepairTwinDbContext>().UseSqlite(connection.ToString()).Options;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var utcTimestamp = new ValueConverter<DateTimeOffset, long>(
            value => value.UtcTicks,
            value => new DateTimeOffset(value, TimeSpan.Zero));

        var customers = modelBuilder.Entity<Customer>();
        customers.Property(customer => customer.Name).HasMaxLength(Customer.NameLimit);
        customers.Property(customer => customer.Phone).HasMaxLength(Customer.PhoneLimit);

        var devices = modelBuilder.Entity<Device>();
        devices.Property(device => device.Model).HasMaxLength(Device.ModelLimit);
        devices.Property(device => device.SerialNumber).HasMaxLength(Device.SerialNumberLimit);
        devices.HasOne<Customer>().WithMany().HasForeignKey(device => device.CustomerId).OnDelete(DeleteBehavior.Restrict);

        var requests = modelBuilder.Entity<ServiceRequest>();
        requests.Ignore(request => request.TrackingNumber);
        requests.Property(request => request.FaultDescription).HasMaxLength(ServiceRequest.DescriptionLimit);
        requests.Property(request => request.RepairNote).HasMaxLength(ServiceRequest.RepairNoteLimit);
        requests.Property(request => request.ReceivedAt).HasConversion(utcTimestamp);
        requests.Property(request => request.Status).IsConcurrencyToken();
        requests.HasOne<Device>().WithMany().HasForeignKey(request => request.DeviceId).OnDelete(DeleteBehavior.Restrict);
        requests.HasMany(request => request.History).WithOne().HasForeignKey(change => change.ServiceRequestId).OnDelete(DeleteBehavior.Restrict);
        requests.Navigation(request => request.History).HasField("_history").UsePropertyAccessMode(PropertyAccessMode.Field);

        var history = modelBuilder.Entity<ServiceStatusChange>();
        history.ToTable("ServiceStatusChanges");
        history.Property(change => change.ChangedAt).HasConversion(utcTimestamp);
    }
}
