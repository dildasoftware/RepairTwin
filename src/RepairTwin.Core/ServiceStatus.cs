namespace RepairTwin.Core;

public enum ServiceStatus
{
    Received = 1,
    UnderInspection = 2,
    Repaired = 3,
    Delivered = 4,
    Rework = 5,
    Cancelled = 6,
    Unrepairable = 7
}
