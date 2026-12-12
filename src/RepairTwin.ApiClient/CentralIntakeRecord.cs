using System.Net.Http.Headers;
using RepairTwin.Core;

namespace RepairTwin.ApiClient;

public sealed record CentralIntakeStatus(ServiceStatus Status, DateTimeOffset ChangedAt, string? RepairNote = null, string? ClosureReason = null);

public sealed record CentralIntakeRecord(string TrackingNumber, int DeviceId, string FaultDescription,
    ServiceStatus Status, IReadOnlyList<CentralIntakeStatus> History, EntityTagHeaderValue? VersionTag);
