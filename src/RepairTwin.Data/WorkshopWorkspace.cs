using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;

namespace RepairTwin.Data;

public sealed class WorkshopWorkspace(RepairTwinDbContext db)
{
    public Task<bool> IsWorkOrderOpenAsync(int workOrderId, CancellationToken cancellationToken = default) =>
        (from order in db.WorkOrders
         join request in db.ServiceRequests on order.ServiceRequestId equals request.Id
         where order.ServiceRequestId == workOrderId &&
            (request.Status == ServiceStatus.Received || request.Status == ServiceStatus.UnderInspection || request.Status == ServiceStatus.Rework)
         select order.ServiceRequestId).AnyAsync(cancellationToken);

    public Task<List<Technician>> ListTechniciansAsync(CancellationToken cancellationToken = default) =>
        db.Technicians.AsNoTracking().OrderBy(technician => technician.Name).ThenBy(technician => technician.Id)
            .ToListAsync(cancellationToken);

    public async Task<int> AddTechnicianAsync(string name, string? specialty, CancellationToken cancellationToken = default)
    {
        var technician = new Technician(name, specialty);
        db.Technicians.Add(technician);
        await db.SaveChangesAsync(cancellationToken);
        return technician.Id;
    }

    public Task<WorkOrder?> FindWorkOrderAsync(int requestId, CancellationToken cancellationToken = default) =>
        db.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(order => order.ServiceRequestId == requestId, cancellationToken);

    public async Task<WorkOrder> SaveWorkOrderAsync(int requestId, int technicianId, WorkPriority priority,
        DateOnly? targetDate, string? diagnosis, int? expectedRevision, FaultCategory? category = null,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await db.ServiceRequests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new InvalidOperationException("Servis kaydı bulunamadı.");
        if (!await db.Technicians.AnyAsync(item => item.Id == technicianId, cancellationToken))
        {
            throw new InvalidOperationException("Seçilen teknisyen bulunamadı.");
        }

        var order = await db.WorkOrders.SingleOrDefaultAsync(item => item.ServiceRequestId == requestId, cancellationToken);
        if (order?.Revision != expectedRevision)
        {
            throw new InvalidOperationException("İş emri değişti. Kaydı yeniden açıp güncel bilgileri kontrol edin.");
        }
        if (order is null)
        {
            order = WorkOrder.Plan(request, technicianId, priority, targetDate, diagnosis, category);
            db.WorkOrders.Add(order);
        }
        else
        {
            order.Update(request, technicianId, priority, targetDate, diagnosis, category);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return order;
    }
}
