using System.Security.Claims;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Core;

namespace RepairTwin.Api;

internal static class WorkOrderStockEndpoints
{
    public static void Map(WebApplication app) =>
        app.MapGet("/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/work-order/parts", ReadAsync)
            .RequireAuthorization(DemoBranchAccess.ReadInventory);

    private static async Task<IResult> ReadAsync(int companyId, int branchId, string trackingNumber, int warehouseId, int? afterPartId,
        int? limit, ClaimsPrincipal user, HttpResponse response, PostgreSqlWorkOrderStock stock, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId) || warehouseId < 1)
        {
            return Results.NotFound();
        }
        if (afterPartId is < 1 || limit is < 1 or > 100)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Stok sayfa bilgisi geçersiz");
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var result = await stock.ReadAsync(actor, requestId, warehouseId, afterPartId ?? 0, limit ?? 40, cancellationToken);
        if (!result.Allowed)
        {
            return Results.Forbid();
        }
        if (result.Page is not { } page)
        {
            return Results.NotFound();
        }

        response.Headers.ETag = ServiceIntakeEndpoints.VersionTag(requestId, page.RequestVersion);
        return Results.Ok(page);
    }
}
