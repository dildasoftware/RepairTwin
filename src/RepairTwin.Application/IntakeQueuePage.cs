using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed record IntakeQueueItem(string TrackingNumber, int DeviceId, DateTimeOffset ReceivedAt, ServiceStatus Status);

public sealed record IntakeQueueCursor(DateTimeOffset ReceivedAt, int RequestId);

public sealed record IntakeQueuePage(IReadOnlyList<IntakeQueueItem> Items, IntakeQueueCursor? Next);
