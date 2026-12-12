using System.Security.Claims;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

internal static class WarehouseInventoryEndpoints
{
    private const string Route = "/api/companies/{companyId:int}/branches/{branchId:int}/warehouses";

    public static void Map(WebApplication app)
    {
        var endpoints = app.MapGroup(Route).RequireAuthorization(DemoBranchAccess.ReadInventory);
        endpoints.MapGet("", ListAsync);
        endpoints.MapGet("/{warehouseId:int}/stock", ReadStockAsync);
    }

    private static async Task<IResult> ListAsync(int companyId, int branchId, ClaimsPrincipal user, HttpResponse response,
        PostgreSqlWarehouseInventory inventory, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        var warehouses = await inventory.ListAsync(DemoBranchAccess.Actor(user, companyId, branchId), cancellationToken);
        return warehouses is null ? Results.Forbid() : Results.Ok(warehouses);
    }

    private static async Task<IResult> ReadStockAsync(int companyId, int branchId, int warehouseId, int? afterPartId, int? limit,
        ClaimsPrincipal user, HttpResponse response, PostgreSqlWarehouseInventory inventory, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (warehouseId < 1)
        {
            return Results.NotFound();
        }
        if (afterPartId is < 1 || limit is < 1 or > 100)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Stok sayfa bilgisi geçersiz");
        }

        var stock = await inventory.ReadStockAsync(DemoBranchAccess.Actor(user, companyId, branchId), warehouseId,
            afterPartId ?? 0, limit ?? 40, cancellationToken);
        if (!stock.Allowed)
        {
            return Results.Forbid();
        }

        return stock.Page is { } page ? Results.Ok(page) : Results.NotFound();
    }
}
