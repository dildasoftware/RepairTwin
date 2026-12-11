using System.Security.Claims;
using RepairTwin.Application;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

internal static class ServiceIntakeEndpoints
{
    private const string RequestsRoute = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests";

    public static void Map(WebApplication app, bool usePostgres)
    {
        var requests = app.MapGroup(RequestsRoute);
        requests.MapPost("", RegisterAsync)
            .RequireAuthorization(usePostgres ? DemoBranchAccess.CreateIntake : DemoBranchAccess.PolicyName);
        requests.MapGet("/{trackingNumber}", FindAsync).RequireAuthorization(DemoBranchAccess.PolicyName);
        if (usePostgres)
        {
            requests.MapGet("/{trackingNumber}/audit", FindAuditAsync).RequireAuthorization(DemoBranchAccess.ReadAcceptanceAudit);
        }
    }

    private static async Task<IResult> RegisterAsync(int companyId, int branchId, RegisterServiceRequest command,
        ClaimsPrincipal user, IDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        try
        {
            var trackingNumber = await intake.RegisterAsync(DemoBranchAccess.Actor(user, companyId, branchId), command, cancellationToken);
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
        ClaimsPrincipal user, IDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        var request = await intake.FindAsync(DemoBranchAccess.Actor(user, companyId, branchId), trackingNumber, cancellationToken);
        if (request is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı");
        }

        return Results.Ok(request);
    }

    private static async Task<IResult> FindAuditAsync(int companyId, int branchId, string trackingNumber,
        ClaimsPrincipal user, PostgreSqlDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        var audit = await intake.FindAuditAsync(DemoBranchAccess.Actor(user, companyId, branchId), trackingNumber, cancellationToken);
        return audit is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Kabul denetim kaydı bulunamadı")
            : Results.Ok(audit);
    }
}
