namespace RepairTwin.Application;

public sealed record CentralOperationsSummary(DateTimeOffset ObservedAt, long Received, long UnderInspection, long Rework,
    long WaitingQuality, long QualityFailed, long ReadyForDelivery, long Delivered, long Cancelled, long Unrepairable,
    long WaitingQuoteApproval)
{
    public long Open => Received + UnderInspection + Rework + WaitingQuality + QualityFailed + ReadyForDelivery;

    public long Total => Open + Delivered + Cancelled + Unrepairable;
}
