using System.Text.Json.Serialization;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Api;

internal readonly record struct DemoIntakeActor(int CompanyId, int BranchId, string StaffId);

internal sealed record DemoIntakeStatus(ServiceStatus Status, DateTimeOffset ChangedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RepairNote = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosureReason = null);

internal sealed record DemoIntakeDetails(string TrackingNumber, int DeviceId, string FaultDescription,
    DateTimeOffset ReceivedAt, ServiceStatus Status, IntakeConditionInput? Condition, IReadOnlyList<DemoIntakeStatus> History,
    [property: JsonIgnore] int? Version = null);

internal interface IDemoBranchIntake
{
    Task<bool> HasAccessAsync(DemoIntakeActor actor, CancellationToken cancellationToken);
    Task<string> RegisterAsync(DemoIntakeActor actor, RegisterServiceRequest command, CancellationToken cancellationToken);
    Task<DemoIntakeDetails?> FindAsync(DemoIntakeActor actor, string trackingNumber, CancellationToken cancellationToken);
}

internal sealed class SqliteDemoBranchIntake(DemoBranchDirectory directory, RepairTwinDbContext db, TimeProvider clock)
    : IDemoBranchIntake
{
    public Task<bool> HasAccessAsync(DemoIntakeActor actor, CancellationToken cancellationToken) =>
        Task.FromResult(directory.Logins.Any(login => login.CompanyId == actor.CompanyId && login.BranchId == actor.BranchId &&
            login.StaffId == actor.StaffId));

    public Task<string> RegisterAsync(DemoIntakeActor actor, RegisterServiceRequest command, CancellationToken cancellationToken) =>
        ForBranch(actor).RegisterAsync(command, cancellationToken);

    public async Task<DemoIntakeDetails?> FindAsync(DemoIntakeActor actor, string trackingNumber, CancellationToken cancellationToken)
    {
        var request = await ForBranch(actor).FindAsync(trackingNumber, cancellationToken);
        return request is null ? null : new DemoIntakeDetails(request.TrackingNumber, request.DeviceId, request.FaultDescription,
            request.ReceivedAt, request.Status, request.IntakeCondition is { } condition
                ? new IntakeConditionInput(condition.Appearance, condition.Accessories, condition.Note) : null,
            request.History.Select(change => new DemoIntakeStatus(change.Status, change.ChangedAt)).ToArray());
    }

    private ServiceIntake ForBranch(DemoIntakeActor actor) =>
        new(new SqliteServiceRequestStore(db, directory.DeviceIdFor(actor.CompanyId, actor.BranchId)), clock);
}
