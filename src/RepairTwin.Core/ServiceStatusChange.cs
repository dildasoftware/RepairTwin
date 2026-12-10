namespace RepairTwin.Core;

public sealed class ServiceStatusChange
{
    internal ServiceStatusChange(ServiceStatus status, DateTimeOffset changedAt, string? repairNote)
    {
        Status = status;
        ChangedAt = changedAt.ToUniversalTime();
        RepairNote = repairNote;
    }

    public int Id { get; private set; }
    public int ServiceRequestId { get; private set; }
    public ServiceStatus Status { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
    public string? RepairNote { get; private set; }
}
