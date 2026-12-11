using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed record RegisterServiceRequest(int DeviceId, string FaultDescription, IntakeConditionInput? Condition = null);
