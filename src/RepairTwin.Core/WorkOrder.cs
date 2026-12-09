namespace RepairTwin.Core;

public enum WorkPriority
{
    Normal = 1,
    High = 2,
    Urgent = 3
}

public sealed class WorkOrder
{
    public const int DiagnosisLimit = 2000;

    private WorkOrder(int serviceRequestId) => ServiceRequestId = serviceRequestId;

    public int ServiceRequestId { get; private set; }
    public int TechnicianId { get; private set; }
    public WorkPriority Priority { get; private set; }
    public DateOnly? TargetDate { get; private set; }
    public string? Diagnosis { get; private set; }
    public int Revision { get; private set; }

    public static WorkOrder Plan(ServiceRequest request, int technicianId, WorkPriority priority, DateOnly? targetDate, string? diagnosis)
    {
        var order = new WorkOrder(request.Id);
        order.Update(request, technicianId, priority, targetDate, diagnosis);
        return order;
    }

    public void Update(ServiceRequest request, int technicianId, WorkPriority priority, DateOnly? targetDate, string? diagnosis)
    {
        if (request.Id <= 0 || request.Id != ServiceRequestId)
        {
            throw new InvalidOperationException("İş emri kayıtlı servis talebine ait olmalıdır.");
        }
        if (!CanPlan(request.Status))
        {
            throw new InvalidOperationException("Onarımı tamamlanan kaydın iş emri değiştirilemez.");
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(technicianId);
        if (!Enum.IsDefined(priority))
        {
            throw new ArgumentOutOfRangeException(nameof(priority), "Geçerli bir öncelik seçin.");
        }
        if (targetDate < DateOnly.FromDateTime(request.ReceivedAt.LocalDateTime))
        {
            throw new ArgumentOutOfRangeException(nameof(targetDate), "Hedef tarih kabul gününden önce olamaz.");
        }

        var note = TextField.Optional(diagnosis, DiagnosisLimit, nameof(diagnosis));
        TechnicianId = technicianId;
        Priority = priority;
        TargetDate = targetDate;
        Diagnosis = note;
        Revision++;
    }

    public static bool CanPlan(ServiceStatus status) => status is ServiceStatus.Received or ServiceStatus.UnderInspection;

    public static bool IsOverdue(ServiceStatus status, DateOnly? targetDate, DateOnly today) =>
        CanPlan(status) && targetDate < today;
}
