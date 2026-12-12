using RepairTwin.Application;

namespace RepairTwin.ApiClient;

public sealed class CentralIntakeSubmission
{
    internal CentralIntakeSubmission(Guid sessionId, RegisterServiceRequest command)
    {
        SessionId = sessionId;
        Command = command;
    }

    internal Guid SessionId { get; }
    public string RecoveryReference { get; } = Guid.NewGuid().ToString("N");
    internal RegisterServiceRequest Command { get; }
}
