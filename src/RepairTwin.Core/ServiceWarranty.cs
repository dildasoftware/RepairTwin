namespace RepairTwin.Core;

public sealed class ServiceWarranty
{
    private ServiceWarranty(int serviceRequestId, DateOnly startsOn, DateOnly endsOn)
    {
        ServiceRequestId = serviceRequestId;
        StartsOn = startsOn;
        EndsOn = endsOn;
    }

    public int ServiceRequestId { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public DateOnly EndsOn { get; private set; }

    public static ServiceWarranty Issue(ServiceRequest deliveredRequest, DateOnly endsOn)
    {
        var delivered = deliveredRequest.History.SingleOrDefault(change => change.Status == ServiceStatus.Delivered);
        if (deliveredRequest.Id <= 0 || deliveredRequest.Status != ServiceStatus.Delivered || delivered is null)
        {
            throw new InvalidOperationException("Garanti yalnızca teslim edilmiş bir onarıma kaydedilir.");
        }
        var startsOn = DateOnly.FromDateTime(delivered.ChangedAt.LocalDateTime);
        // Teslimle aynı gün biten garanti anlamsızdır ve çoğunlukla tarih seçilmeden kaydedildiğini gösterir.
        if (endsOn <= startsOn)
        {
            throw new ArgumentOutOfRangeException(nameof(endsOn), "Garanti bitişi teslim gününden sonra olmalıdır.");
        }
        return new ServiceWarranty(deliveredRequest.Id, startsOn, endsOn);
    }

    public bool Covers(ServiceRequest original, ServiceRequest candidate)
    {
        if (original.Id != ServiceRequestId || original.DeviceId != candidate.DeviceId ||
            original.ReceivedAt > candidate.ReceivedAt || (original.ReceivedAt == candidate.ReceivedAt && original.Id >= candidate.Id))
        {
            return false;
        }
        var delivery = original.History.SingleOrDefault(change => change.Status == ServiceStatus.Delivered);
        return delivery is not null && candidate.ReceivedAt >= delivery.ChangedAt &&
            DateOnly.FromDateTime(candidate.ReceivedAt.LocalDateTime) <= EndsOn;
    }
}

public sealed class WarrantyReturn
{
    public const int NoteLimit = 500;

    private WarrantyReturn(int serviceRequestId, int originalServiceRequestId, string note)
    {
        ServiceRequestId = serviceRequestId;
        OriginalServiceRequestId = originalServiceRequestId;
        Note = note;
    }

    public int ServiceRequestId { get; private set; }
    public int OriginalServiceRequestId { get; private set; }
    public string Note { get; private set; }

    public static WarrantyReturn Link(ServiceRequest request, ServiceRequest original, ServiceWarranty warranty, string note)
    {
        if (request.Id <= 0 || !WorkOrder.CanPlan(request.Status))
        {
            throw new InvalidOperationException("Garanti bağlantısı yalnızca açık servis kabulüne eklenebilir.");
        }
        if (!warranty.Covers(original, request))
        {
            throw new InvalidOperationException("Önceki onarım bu cihazın kabul tarihinde garanti kapsamında değil.");
        }
        if (string.IsNullOrWhiteSpace(note))
        {
            throw new ArgumentException("Garanti bağlantısının gerekçesini yazın.", nameof(note));
        }
        return new WarrantyReturn(request.Id, original.Id, TextField.Required(note, NoteLimit, nameof(note)));
    }
}
