using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed record AssignWorkOrder(int TechnicianId, WorkPriority Priority);

public sealed record CentralWorkOrder(string TrackingNumber, int TechnicianId, string TechnicianName,
    WorkPriority Priority, int Revision, DateTimeOffset UpdatedAt);
