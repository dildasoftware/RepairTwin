using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed record RecordCentralPartMovement(Guid OperationId, int WarehouseId, int PartId, PartMovementKind Kind, int Quantity);
