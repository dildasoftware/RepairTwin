namespace RepairTwin.Core;

public sealed class ServiceStatusChange
{
    internal ServiceStatusChange(ServiceStatus status, DateTimeOffset changedAt)
    {
        Status = status;
        ChangedAt = changedAt.ToUniversalTime();
    }

    public int Id { get; private set; }
    public int ServiceRequestId { get; private set; }
    public ServiceStatus Status { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
}
