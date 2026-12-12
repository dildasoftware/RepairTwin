namespace RepairTwin.Core;

public enum QuoteStatus
{
    AwaitingDecision = 1,
    Approved = 2,
    Rejected = 3
}

public enum QuoteLineKind
{
    Part = 1,
    Labor = 2
}

public sealed record QuoteLineInput(QuoteLineKind Kind, string Description, int Quantity, long UnitPriceMinor);

public sealed class ServiceQuote
{
    public const int DecisionNoteLimit = 500;
    public const int MaxLines = 100;
    private readonly List<QuoteLine> _lines = [];

    private ServiceQuote(int workOrderId, int version, DateTimeOffset createdAt)
    {
        WorkOrderId = workOrderId;
        Version = version;
        CreatedAt = createdAt.ToUniversalTime();
    }

    public int Id { get; private set; }
    public int WorkOrderId { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public QuoteStatus Status { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionNote { get; private set; }
    public IReadOnlyList<QuoteLine> Lines => _lines.AsReadOnly();
    public long TotalMinor => _lines.Sum(line => line.TotalMinor);

    public static ServiceQuote Submit(int workOrderId, int version, DateTimeOffset createdAt, IReadOnlyList<QuoteLineInput> lines)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workOrderId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        if (lines.Count is < 1 or > MaxLines)
        {
            throw new ArgumentException($"Teklif 1 ile {MaxLines} arasında kalem içermelidir.", nameof(lines));
        }

        var quote = new ServiceQuote(workOrderId, version, createdAt) { Status = QuoteStatus.AwaitingDecision };
        quote._lines.AddRange(lines.Select(line => new QuoteLine(line.Kind, line.Description, line.Quantity, line.UnitPriceMinor)));
        return quote;
    }

    public void RecordDecision(bool approved, string? note, DateTimeOffset decidedAt)
    {
        if (Status != QuoteStatus.AwaitingDecision)
        {
            throw new InvalidOperationException("Karar verilmiş bir teklif değiştirilemez.");
        }
        if (decidedAt < CreatedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(decidedAt), "Karar zamanı teklif zamanından önce olamaz.");
        }

        DecisionNote = NormalizeDecisionNote(note);
        Status = approved ? QuoteStatus.Approved : QuoteStatus.Rejected;
        DecidedAt = decidedAt.ToUniversalTime();
    }

    public static string? NormalizeDecisionNote(string? note) => TextField.Optional(note, DecisionNoteLimit, nameof(note));
}

public sealed class QuoteLine
{
    public const int DescriptionLimit = 200;
    public const int MaxQuantity = 10_000;
    public const long MaxUnitPriceMinor = 100_000_000;

    internal QuoteLine(QuoteLineKind kind, string description, int quantity, long unitPriceMinor)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "Geçerli bir kalem türü seçin.");
        }
        if (quantity is < 1 or > MaxQuantity)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), $"Adet 1 ile {MaxQuantity} arasında olmalıdır.");
        }
        if (unitPriceMinor is < 0 or > MaxUnitPriceMinor)
        {
            throw new ArgumentOutOfRangeException(nameof(unitPriceMinor), "Birim fiyat izin verilen aralıkta olmalıdır.");
        }

        Kind = kind;
        Description = TextField.Required(description, DescriptionLimit, nameof(description));
        Quantity = quantity;
        UnitPriceMinor = unitPriceMinor;
    }

    public int Id { get; private set; }
    public int ServiceQuoteId { get; private set; }
    public QuoteLineKind Kind { get; private set; }
    public string Description { get; private set; }
    public int Quantity { get; private set; }
    public long UnitPriceMinor { get; private set; }
    public long TotalMinor => Quantity * UnitPriceMinor;
}
