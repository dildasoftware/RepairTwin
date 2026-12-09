namespace RepairTwin.Core;

public sealed class QualityCheck
{
    public const int NoteLimit = 1000;

    private QualityCheck(int serviceRequestId, bool passed, string? note, DateTimeOffset checkedAt)
    {
        ServiceRequestId = serviceRequestId;
        Passed = passed;
        Note = note;
        CheckedAt = checkedAt.ToUniversalTime();
    }

    public int Id { get; private set; }
    public int ServiceRequestId { get; private set; }
    public bool Passed { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }

    public static QualityCheck Record(ServiceRequest request, bool passed, string? note, DateTimeOffset checkedAt,
        DateTimeOffset? previousCheckAt)
    {
        if (request.Status != ServiceStatus.Repaired)
        {
            throw new InvalidOperationException("Kalite kontrol yalnızca onarımı tamamlanmış kayıtlara eklenebilir.");
        }
        if (checkedAt < request.History[^1].ChangedAt || checkedAt < previousCheckAt)
        {
            throw new ArgumentOutOfRangeException(nameof(checkedAt), "Kontrol zamanı önceki işlemden eski olamaz.");
        }

        var explanation = TextField.Optional(note, NoteLimit, nameof(note));
        if (!passed && explanation is null)
        {
            throw new ArgumentException("Başarısız kontrolde bulguyu yazın.", nameof(note));
        }
        return new QualityCheck(request.Id, passed, explanation, checkedAt);
    }
}
