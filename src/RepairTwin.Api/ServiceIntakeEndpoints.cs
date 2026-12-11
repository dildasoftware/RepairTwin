using RepairTwin.Application;

namespace RepairTwin.Api;

internal static class ServiceIntakeEndpoints
{
    private const string RequestsRoute = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests";

    public static void Map(WebApplication app)
    {
        var requests = app.MapGroup(RequestsRoute).RequireAuthorization(DemoBranchAccess.PolicyName);
        requests.MapPost("", RegisterAsync);
        requests.MapGet("/{trackingNumber}", FindAsync);
    }

    private static async Task<IResult> RegisterAsync(int companyId, int branchId, RegisterServiceRequest command,
        DemoBranchIntake intakes, CancellationToken cancellationToken)
    {
        try
        {
            var trackingNumber = await intakes.ForBranch(companyId, branchId).RegisterAsync(command, cancellationToken);
            var location = FormattableString.Invariant($"/api/companies/{companyId}/branches/{branchId}/service-requests/{trackingNumber}");
            return Results.Created(location, new { trackingNumber });
        }
        catch (ArgumentException exception)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz servis kabulü",
                detail: exception.Message);
        }
        catch (ServiceIntakeDeviceNotFoundException exception)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Cihaz bulunamadı",
                detail: exception.Message);
        }
    }

    private static async Task<IResult> FindAsync(int companyId, int branchId, string trackingNumber,
        DemoBranchIntake intakes, CancellationToken cancellationToken)
    {
        var request = await intakes.ForBranch(companyId, branchId).FindAsync(trackingNumber, cancellationToken);
        if (request is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı");
        }

        return Results.Ok(new
        {
            request.TrackingNumber,
            request.DeviceId,
            request.FaultDescription,
            request.ReceivedAt,
            request.Status,
            Condition = request.IntakeCondition is { } condition
                ? new { condition.Appearance, condition.Accessories, condition.Note }
                : null,
            History = request.History.Select(change => new { change.Status, change.ChangedAt })
        });
    }
}
