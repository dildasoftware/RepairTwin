using RepairTwin.Application;

namespace RepairTwin.Api;

internal static class ServiceIntakeEndpoints
{
    private const string RequestsPath = "/api/service-requests";

    public static void Map(WebApplication app)
    {
        var requests = app.MapGroup(RequestsPath);
        requests.MapPost("", RegisterAsync);
        requests.MapGet("/{trackingNumber}", FindAsync);
    }

    private static async Task<IResult> RegisterAsync(RegisterServiceRequest command, ServiceIntake intake,
        CancellationToken cancellationToken)
    {
        try
        {
            var trackingNumber = await intake.RegisterAsync(command, cancellationToken);
            return Results.Created($"{RequestsPath}/{trackingNumber}", new { trackingNumber });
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

    private static async Task<IResult> FindAsync(string trackingNumber, ServiceIntake intake,
        CancellationToken cancellationToken)
    {
        var request = await intake.FindAsync(trackingNumber, cancellationToken);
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
