using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed record CentralDeviceProfile(int DeviceId, string Model, string? SerialNumber, int? CustomerId, string? CustomerName);

public sealed record CentralDevicePage(IReadOnlyList<CentralDeviceProfile> Items, int? AfterDeviceId);

public sealed record CentralDeviceVisit(string TrackingNumber, DateTimeOffset ReceivedAt, ServiceStatus Status);

public sealed record CentralDeviceServiceHistory(CentralDeviceProfile Device, IReadOnlyList<CentralDeviceVisit> Visits, IntakeQueueCursor? NextCursor);
