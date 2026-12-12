namespace RepairTwin.Core;

public sealed class QualityCheck
{
    public const int NoteLimit = 1000;
    private readonly List<QualityCheckItem> _items = [];

    private QualityCheck(int serviceRequestId, int? repairStatusChangeId, bool passed, string? note, DateTimeOffset checkedAt)
    {
        ServiceRequestId = serviceRequestId;
        RepairStatusChangeId = repairStatusChangeId;
        Passed = passed;
        Note = note;
        CheckedAt = checkedAt.ToUniversalTime();
    }

    public int Id { get; private set; }
    public int ServiceRequestId { get; private set; }
    public int? RepairStatusChangeId { get; private set; }
    public bool Passed { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }
    public IReadOnlyList<QualityCheckItem> Items => _items.AsReadOnly();

    public static QualityCheck Record(ServiceRequest request, FaultCategory? category, IReadOnlyList<QualityTestInput> results,
        string? note, DateTimeOffset checkedAt, QualityCheck? previous)
    {
        if (request.Status != ServiceStatus.Repaired)
        {
            throw new InvalidOperationException("Kalite kontrol yalnızca onarımı tamamlanmış kayıtlara eklenebilir.");
        }
        if (previous is { Passed: false } && request.IsCurrentRepairCheck(previous))
        {
            throw new InvalidOperationException("Yeni bir kontrol öncesinde cihazı atölyeye geri alıp onarımı tamamlayın.");
        }
        var repair = request.History[^1];
        if (checkedAt < repair.ChangedAt || checkedAt < previous?.CheckedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(checkedAt), "Kontrol zamanı önceki işlemden eski olamaz.");
        }

        var evaluation = Evaluate(category, results, note);
        var check = new QualityCheck(request.Id, repair.Id, evaluation.Passed, evaluation.Note, checkedAt);
        check._items.AddRange(evaluation.Items);
        return check;
    }

    public static (bool Passed, string? Note, IReadOnlyList<QualityCheckItem> Items) Evaluate(
        FaultCategory? category, IReadOnlyList<QualityTestInput> results, string? note)
    {
        ArgumentNullException.ThrowIfNull(results);
        var expected = QualityChecklist.For(category);
        if (results.Count != expected.Count || results.Any(result => result is null) ||
            expected.Any(test => results.Count(result => result.Kind == test.Kind) != 1))
        {
            throw new ArgumentException("Listedeki her kontrol için bir sonuç seçin.");
        }

        var passed = results.All(result => result.Passed);
        var explanation = TextField.Optional(note, NoteLimit, nameof(note));
        if (!passed && explanation is null)
        {
            throw new ArgumentException("Başarısız kontrolde bulguyu yazın.");
        }
        var outcomes = results.ToDictionary(result => result.Kind, result => result.Passed);
        return (passed, explanation, expected.Select(test => new QualityCheckItem(test.Kind, test.Label, outcomes[test.Kind])).ToArray());
    }
}
