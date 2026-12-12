using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed record RecordCentralQualityCheck(int RepairVersion, IReadOnlyList<QualityTestInput> Results, string? Note);

public sealed record CentralQualityItem(QualityTestKind Kind, string Label, bool Passed);

public sealed record CentralQualityResult(string CheckedBy, DateTimeOffset CheckedAt, bool Passed, string? Note,
    IReadOnlyList<CentralQualityItem> Items);

public sealed record CentralQualityCheck(string TrackingNumber, int RepairVersion, bool CanRecord,
    IReadOnlyList<QualityTest> Checklist, CentralQualityResult? Result);

public sealed record CentralQualityHistoryEntry(int RepairVersion, CentralQualityResult Result);

public sealed record CentralQualityHistoryPage(IReadOnlyList<CentralQualityHistoryEntry> Entries, int? BeforeRepairVersion);
