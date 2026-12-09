using System.Globalization;

namespace RepairTwin.Core;

public sealed class ServiceRequest
{
    public const int DescriptionLimit = 2000;
    public const int RepairNoteLimit = 2000;
    internal const string TrackingPrefix = "RT-";

    private readonly List<ServiceStatusChange> _history = [];

    private ServiceRequest(int deviceId, string faultDescription, DateTimeOffset receivedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(deviceId);

        DeviceId = deviceId;
        FaultDescription = TextField.Required(faultDescription, DescriptionLimit, nameof(faultDescription));
        ReceivedAt = receivedAt.ToUniversalTime();
    }

    public int Id { get; private set; }
    public int DeviceId { get; private set; }
    public string FaultDescription { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public ServiceStatus Status { get; private set; }
    public string? RepairNote { get; private set; }
    public string TrackingNumber => TrackingPrefix + Id.ToString("D6", CultureInfo.InvariantCulture);
    public IReadOnlyList<ServiceStatusChange> History => _history.AsReadOnly();

    public static ServiceRequest Receive(int deviceId, string faultDescription, DateTimeOffset receivedAt)
    {
        var request = new ServiceRequest(deviceId, faultDescription, receivedAt);
        request.RecordStatus(ServiceStatus.Received, request.ReceivedAt);
        return request;
    }

    public void BeginInspection(DateTimeOffset changedAt) =>
        Advance(ServiceStatus.Received, ServiceStatus.UnderInspection, changedAt);

    public void CompleteRepair(string repairNote, DateTimeOffset changedAt)
    {
        var note = TextField.Required(repairNote, RepairNoteLimit, nameof(repairNote));
        Advance(ServiceStatus.UnderInspection, ServiceStatus.Repaired, changedAt);
        RepairNote = note;
    }

    public void Deliver(DateTimeOffset changedAt) =>
        Advance(ServiceStatus.Repaired, ServiceStatus.Delivered, changedAt);

    private void Advance(ServiceStatus requiredStatus, ServiceStatus nextStatus, DateTimeOffset changedAt)
    {
        if (Status != requiredStatus)
        {
            throw new InvalidOperationException("Bu işlem kaydın mevcut durumunda yapılamaz.");
        }

        if (changedAt < _history[^1].ChangedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(changedAt), "İşlem zamanı önceki durum kaydından eski olamaz.");
        }

        RecordStatus(nextStatus, changedAt);
    }

    private void RecordStatus(ServiceStatus status, DateTimeOffset changedAt)
    {
        Status = status;
        _history.Add(new ServiceStatusChange(status, changedAt));
    }
}
