using System.Security.Claims;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api;

internal static class WorkOrderPartMovementEndpoints
{
    public static void Map(WebApplication app) =>
        app.MapPost("/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/work-order/parts/movements", RecordAsync)
            .RequireAuthorization(DemoBranchAccess.AllocateInventory);

    private static async Task<IResult> RecordAsync(int companyId, int branchId, string trackingNumber, RecordCentralPartMovement command,
        ClaimsPrincipal user, HttpContext http, PostgreSqlWorkOrderPartMovements movements, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }
        if (command.OperationId == Guid.Empty || command.WarehouseId < 1 || command.PartId < 1 ||
            command.Quantity is < 1 or > StockPart.StockLimit ||
            command.Kind is not (PartMovementKind.Reservation or PartMovementKind.Release or PartMovementKind.Consumption))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Parça hareketi geçersiz");
        }
        if (!http.Request.Headers.TryGetValue("If-Match", out var tags))
        {
            return Results.Problem(statusCode: StatusCodes.Status428PreconditionRequired, title: "Parça hareketi için If-Match gerekir");
        }
        if (tags.Count != 1 || !ServiceIntakeEndpoints.TryParseVersionTag(tags[0], out var taggedId, out var expectedVersion))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir servis kaydı sürüm etiketi gerekir");
        }
        if (taggedId != requestId)
        {
            return Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Servis kaydı sürümü değişti");
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var result = await movements.RecordAsync(actor, requestId, expectedVersion, command, cancellationToken);
        return result switch
        {
            PartMovementOutcome.Recorded => Results.NoContent(),
            PartMovementOutcome.MissingRequest => Results.NotFound(),
            PartMovementOutcome.Forbidden => Results.Forbid(),
            PartMovementOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Servis kaydı sürümü değişti"),
            PartMovementOutcome.WorkNotOpen => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "İş emri parça hareketine açık değil"),
            PartMovementOutcome.ConflictingOperation => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "İşlem kimliği farklı bir harekette kullanıldı"),
            PartMovementOutcome.QuoteApprovalRequired => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Geçerli teklif onaylanmalı"),
            _ => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Seçilen depoda kullanılabilir stok veya iş emri rezervasyonu yetersiz")
        };
    }
}
