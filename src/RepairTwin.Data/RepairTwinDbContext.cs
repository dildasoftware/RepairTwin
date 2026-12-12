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
    public DbSet<Technician> Technicians => Set<Technician>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<ServiceQuote> ServiceQuotes => Set<ServiceQuote>();
    public DbSet<StockPart> StockParts => Set<StockPart>();
    public DbSet<PartAllocation> PartAllocations => Set<PartAllocation>();
    public DbSet<PartStockMovement> PartStockMovements => Set<PartStockMovement>();
    public DbSet<QualityCheck> QualityChecks => Set<QualityCheck>();
    public DbSet<ServiceWarranty> ServiceWarranties => Set<ServiceWarranty>();
    public DbSet<WarrantyReturn> WarrantyReturns => Set<WarrantyReturn>();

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

        var conditions = modelBuilder.Entity<IntakeCondition>();
        conditions.ToTable("IntakeConditions");
        conditions.HasKey(condition => condition.ServiceRequestId);
        conditions.Property(condition => condition.Accessories).HasMaxLength(IntakeCondition.AccessoriesLimit);
        conditions.Property(condition => condition.Note).HasMaxLength(IntakeCondition.NoteLimit);
        requests.HasOne(request => request.IntakeCondition).WithOne().HasForeignKey<IntakeCondition>(condition => condition.ServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);

        var history = modelBuilder.Entity<ServiceStatusChange>();
        history.ToTable("ServiceStatusChanges");
        history.Property(change => change.ChangedAt).HasConversion(utcTimestamp);
        history.Property(change => change.RepairNote).HasMaxLength(ServiceRequest.RepairNoteLimit);
        history.Property(change => change.ClosureReason).HasMaxLength(ServiceRequest.ClosureReasonLimit);

        var technicians = modelBuilder.Entity<Technician>();
        technicians.Property(technician => technician.Name).HasMaxLength(Technician.NameLimit);
        technicians.Property(technician => technician.Specialty).HasMaxLength(Technician.SpecialtyLimit);

        var orders = modelBuilder.Entity<WorkOrder>();
        orders.HasKey(order => order.ServiceRequestId);
        orders.Property(order => order.ServiceRequestId).ValueGeneratedNever();
        orders.Property(order => order.Diagnosis).HasMaxLength(WorkOrder.DiagnosisLimit);
        orders.Property(order => order.Revision).IsConcurrencyToken();
        orders.HasOne<ServiceRequest>().WithOne()
            .HasForeignKey<WorkOrder>(order => order.ServiceRequestId).OnDelete(DeleteBehavior.Restrict);
        orders.HasOne<Technician>().WithMany()
            .HasForeignKey(order => order.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var quotes = modelBuilder.Entity<ServiceQuote>();
        quotes.Ignore(quote => quote.TotalMinor);
        quotes.Property(quote => quote.CreatedAt).HasConversion(utcTimestamp);
        quotes.Property(quote => quote.DecidedAt).HasConversion(utcTimestamp);
        quotes.Property(quote => quote.DecisionNote).HasMaxLength(ServiceQuote.DecisionNoteLimit);
        quotes.Property(quote => quote.Status).IsConcurrencyToken();
        quotes.HasIndex(quote => new { quote.WorkOrderId, quote.Version }).IsUnique();
        quotes.HasOne<WorkOrder>().WithMany().HasForeignKey(quote => quote.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        quotes.HasMany(quote => quote.Lines).WithOne().HasForeignKey(line => line.ServiceQuoteId).OnDelete(DeleteBehavior.Restrict);
        quotes.Navigation(quote => quote.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);

        var quoteLines = modelBuilder.Entity<QuoteLine>();
        quoteLines.Ignore(line => line.TotalMinor);
        quoteLines.Property(line => line.Description).HasMaxLength(QuoteLine.DescriptionLimit);

        var parts = modelBuilder.Entity<StockPart>();
        parts.Ignore(part => part.Available);
        parts.Property(part => part.Code).HasMaxLength(StockPart.CodeLimit);
        parts.Property(part => part.Name).HasMaxLength(StockPart.NameLimit);
        parts.Property(part => part.OnHand).IsConcurrencyToken();
        parts.Property(part => part.Reserved).IsConcurrencyToken();
        parts.HasIndex(part => part.Code).IsUnique();

        var allocations = modelBuilder.Entity<PartAllocation>();
        allocations.HasKey(item => new { item.WorkOrderId, item.StockPartId });
        allocations.HasOne<WorkOrder>().WithMany().HasForeignKey(item => item.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        allocations.HasOne<StockPart>().WithMany().HasForeignKey(item => item.StockPartId).OnDelete(DeleteBehavior.Restrict);

        var movements = modelBuilder.Entity<PartStockMovement>();
        movements.Property(item => item.RecordedAt).HasConversion(utcTimestamp);
        movements.HasOne<StockPart>().WithMany().HasForeignKey(item => item.StockPartId).OnDelete(DeleteBehavior.Restrict);
        movements.HasOne<WorkOrder>().WithMany().HasForeignKey(item => item.WorkOrderId).OnDelete(DeleteBehavior.Restrict);

        var checks = modelBuilder.Entity<QualityCheck>();
        checks.Property(check => check.Note).HasMaxLength(QualityCheck.NoteLimit);
        checks.Property(check => check.CheckedAt).HasConversion(utcTimestamp);
        checks.HasOne<ServiceRequest>().WithMany().HasForeignKey(check => check.ServiceRequestId).OnDelete(DeleteBehavior.Restrict);
        checks.HasOne<ServiceStatusChange>().WithMany().HasForeignKey(check => check.RepairStatusChangeId).OnDelete(DeleteBehavior.Restrict);
        checks.HasMany(check => check.Items).WithOne().HasForeignKey(item => item.QualityCheckId).OnDelete(DeleteBehavior.Restrict);
        checks.Navigation(check => check.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);

        var checkItems = modelBuilder.Entity<QualityCheckItem>();
        checkItems.ToTable("QualityCheckItems");
        checkItems.HasKey(item => new { item.QualityCheckId, item.Kind });
        checkItems.Property(item => item.Label).HasMaxLength(120);

        var warranties = modelBuilder.Entity<ServiceWarranty>();
        warranties.HasKey(warranty => warranty.ServiceRequestId);
        warranties.HasOne<ServiceRequest>().WithOne().HasForeignKey<ServiceWarranty>(warranty => warranty.ServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);

        var returns = modelBuilder.Entity<WarrantyReturn>();
        returns.HasKey(item => item.ServiceRequestId);
        returns.Property(item => item.Note).HasMaxLength(WarrantyReturn.NoteLimit);
        returns.HasOne<ServiceRequest>().WithOne().HasForeignKey<WarrantyReturn>(item => item.ServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        returns.HasOne<ServiceWarranty>().WithMany().HasForeignKey(item => item.OriginalServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
