using System.Globalization;

namespace RepairTwin.Core;

public sealed class ServiceRequest
{
    public const int DescriptionLimit = 2000;
    public const int RepairNoteLimit = 2000;
    public const int ClosureReasonLimit = 500;
    private const string TrackingPrefix = "RT-";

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
    public IntakeCondition? IntakeCondition { get; private set; }
    public string TrackingNumber => FormatTrackingNumber(Id);
    public IReadOnlyList<ServiceStatusChange> History => _history.AsReadOnly();

    public static string FormatTrackingNumber(int id) => TrackingPrefix + id.ToString("D6", CultureInfo.InvariantCulture);

    public static bool TryParseTrackingNumber(string? value, out int id)
    {
        id = 0;
        var number = value.AsSpan().Trim();
        return number.StartsWith(TrackingPrefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(number[TrackingPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out id) &&
            id > 0;
    }

    public static ServiceRequest Receive(int deviceId, string faultDescription, DateTimeOffset receivedAt,
        IntakeConditionInput? condition = null)
    {
        var request = new ServiceRequest(deviceId, faultDescription, receivedAt);
        request.IntakeCondition = condition is null ? null : IntakeCondition.Capture(condition);
        request.RecordStatus(ServiceStatus.Received, request.ReceivedAt);
        return request;
    }

    public void BeginInspection(DateTimeOffset changedAt) =>
        Advance(ServiceStatus.Received, ServiceStatus.UnderInspection, changedAt);

    public void CompleteRepair(string repairNote, DateTimeOffset changedAt)
    {
        var note = NormalizeRepairNote(repairNote);
        var required = Status == ServiceStatus.Rework ? ServiceStatus.Rework : ServiceStatus.UnderInspection;
        Advance(required, ServiceStatus.Repaired, changedAt, note);
        RepairNote = note;
    }

    public static string NormalizeRepairNote(string repairNote) => TextField.Required(repairNote, RepairNoteLimit, nameof(repairNote));

    public void ReopenForRepair(QualityCheck? check, DateTimeOffset changedAt)
    {
        if (Status != ServiceStatus.Repaired || check is not { Passed: false } || !IsCurrentRepairCheck(check))
        {
            throw new InvalidOperationException("Atölyeye dönüş için son onarıma ait başarısız bir kalite kontrolü gerekir.");
        }
        if (changedAt < check.CheckedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(changedAt), "Atölyeye dönüş zamanı kalite kontrolünden önce olamaz.");
        }
        Advance(ServiceStatus.Repaired, ServiceStatus.Rework, changedAt);
    }

    public void Deliver(DateTimeOffset changedAt) =>
        Advance(ServiceStatus.Repaired, ServiceStatus.Delivered, changedAt);

    public static bool CanCloseTo(ServiceStatus current, ServiceStatus outcome) => outcome switch
    {
        ServiceStatus.Cancelled => current is ServiceStatus.Received or ServiceStatus.UnderInspection or ServiceStatus.Rework,
        ServiceStatus.Unrepairable => current is ServiceStatus.UnderInspection or ServiceStatus.Rework,
        _ => false
    };

    public static bool IsTerminal(ServiceStatus status) =>
        status is ServiceStatus.Delivered or ServiceStatus.Cancelled or ServiceStatus.Unrepairable;

    public void Close(ServiceStatus outcome, string reason, DateTimeOffset changedAt)
    {
        if (!CanCloseTo(Status, outcome))
        {
            throw new InvalidOperationException("Servis kaydı mevcut durumunda bu sonuçla kapatılamaz.");
        }

        Advance(Status, outcome, changedAt, closureReason: NormalizeClosureReason(reason));
    }

    public static string NormalizeClosureReason(string reason) => TextField.Required(reason, ClosureReasonLimit, nameof(reason));

    public bool IsCurrentRepairCheck(QualityCheck check) => Status == ServiceStatus.Repaired &&
        check.ServiceRequestId == Id && check.RepairStatusChangeId == _history[^1].Id;

    private void Advance(ServiceStatus requiredStatus, ServiceStatus nextStatus, DateTimeOffset changedAt,
        string? repairNote = null, string? closureReason = null)
    {
        if (Status != requiredStatus)
        {
            throw new InvalidOperationException("Bu işlem kaydın mevcut durumunda yapılamaz.");
        }

        if (changedAt < _history[^1].ChangedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(changedAt), "İşlem zamanı önceki durum kaydından eski olamaz.");
        }

        RecordStatus(nextStatus, changedAt, repairNote, closureReason);
    }

    private void RecordStatus(ServiceStatus status, DateTimeOffset changedAt, string? repairNote = null, string? closureReason = null)
    {
        Status = status;
        _history.Add(new ServiceStatusChange(status, changedAt, repairNote, closureReason));
    }
}
