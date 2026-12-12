using RepairTwin.Core;

namespace RepairTwin.Application;

public enum ServiceReceiptKind
{
    Acceptance,
    Delivery
}

public sealed record ServiceReceipt(string TrackingNumber, string CustomerName, string DeviceModel, string? SerialNumber,
    DateTimeOffset ReceivedAt, string FaultDescription, IntakeConditionInput? Condition, ServiceDeliveryReceipt? Delivery);

public sealed record ServiceDeliveryReceipt(DateTimeOffset DeliveredAt, string? RepairNote, ServiceReceiptQuality? Quality,
    DateOnly? WarrantyEndsOn);

public sealed record ServiceReceiptQuality(DateTimeOffset CheckedAt, bool Passed, string? Note);
