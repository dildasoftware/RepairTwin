using System.Text.Json.Serialization;
using RepairTwin.Core;

namespace RepairTwin.Application;

public enum CentralQuoteDecisionChannel
{
    InPerson = 1,
    Phone = 2,
    Email = 3,
    /// <summary>Müşteri kararı takip bağlantısından kendisi verdi; personel bu kanalı seçemez.</summary>
    OnlineLink = 4
}

public sealed record SubmitCentralQuote(int? ExpectedLatestVersion, IReadOnlyList<QuoteLineInput> Lines);

public sealed record RecordCentralQuoteDecision([property: JsonRequired] bool Approved, CentralQuoteDecisionChannel Channel, string? Note);

public sealed record CentralQuoteLine(QuoteLineKind Kind, string Description, int Quantity, long UnitPriceMinor)
{
    public long TotalMinor => Quantity * UnitPriceMinor;
}

public sealed record CentralQuoteDecision(bool Approved, CentralQuoteDecisionChannel Channel, string? Note, string? RecordedBy,
    DateTimeOffset RecordedAt);

public sealed record CentralQuote(string TrackingNumber, int Version, string CreatedBy, DateTimeOffset CreatedAt,
    IReadOnlyList<CentralQuoteLine> Lines, CentralQuoteDecision? Decision)
{
    public string CurrencyCode => "TRY";
    public long TotalMinor => Lines.Sum(line => line.TotalMinor);
}
