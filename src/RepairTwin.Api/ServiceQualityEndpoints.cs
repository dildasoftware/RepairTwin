using System.Security.Claims;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api;

internal static class ServiceQualityEndpoints
{
    private const string Route = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/quality";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).RequireAuthorization(DemoBranchAccess.ReadQuality);
        app.MapGet(Route + "/history", ReadHistoryAsync).RequireAuthorization(DemoBranchAccess.ReadQuality);
        app.MapPost(Route, RecordAsync).RequireAuthorization(DemoBranchAccess.RecordQuality);
    }

    private static async Task<IResult> ReadAsync(int companyId, int branchId, string trackingNumber, ClaimsPrincipal user,
        PostgreSqlServiceQuality quality, HttpResponse response, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }

        var current = await quality.ReadAsync(DemoBranchAccess.Actor(user, companyId, branchId), requestId, cancellationToken);
        return current.View is { } view ? Results.Ok(view) : Failure(current.Status);
    }

    private static async Task<IResult> ReadHistoryAsync(int companyId, int branchId, string trackingNumber, int? limit,
        int? beforeRepairVersion, ClaimsPrincipal user, PostgreSqlServiceQuality quality, HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (limit is < 1 or > 50 || beforeRepairVersion is < 1)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Kalite geçmişi sayfa bilgisi geçersiz");
        }
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }

        var history = await quality.ReadHistoryAsync(DemoBranchAccess.Actor(user, companyId, branchId), requestId,
            limit ?? 20, beforeRepairVersion, cancellationToken);
        return history.Page is { } page ? Results.Ok(page) : Failure(history.Status);
    }

    private static async Task<IResult> RecordAsync(int companyId, int branchId, string trackingNumber, RecordCentralQualityCheck command,
        ClaimsPrincipal user, PostgreSqlServiceQuality quality, HttpResponse response, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }
        if (command.RepairVersion < 1)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir onarım sürümü gerekir");
        }

        (bool Passed, string? Note, IReadOnlyList<QualityCheckItem> Items) evaluation;
        try
        {
            evaluation = QualityCheck.Evaluate(null, command.Results, command.Note);
        }
        catch (ArgumentException error)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Kalite kontrolü eksik veya hatalı", detail: error.Message);
        }

        var outcome = await quality.RecordAsync(DemoBranchAccess.Actor(user, companyId, branchId), requestId, command.RepairVersion,
            evaluation, cancellationToken);
        return outcome == QualityOutcome.Saved ? Results.NoContent() : Failure(outcome);
    }

    private static IResult Failure(QualityOutcome outcome) => outcome switch
    {
        QualityOutcome.Forbidden => Results.Forbid(),
        QualityOutcome.NotRepaired => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Onarım tamamlanmadan kalite kontrolü yapılamaz"),
        QualityOutcome.StaleRepair => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Onarım sürümü değişti"),
        QualityOutcome.AlreadyRecorded => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Bu onarımın kalite kararı zaten kayıtlı"),
        _ => Results.NotFound()
    };
}
