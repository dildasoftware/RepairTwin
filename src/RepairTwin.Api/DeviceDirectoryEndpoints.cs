using System.Security.Claims;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;

namespace RepairTwin.Api;

internal static class DeviceDirectoryEndpoints
{
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/companies/{companyId:int}/branches/{branchId:int}/devices")
            .RequireAuthorization(DemoBranchAccess.ReadCustomers);
        routes.MapGet("", ListAsync);
        routes.MapGet("/{deviceId:int}/service-history", ReadHistoryAsync);
    }

    private static async Task<IResult> ListAsync(int companyId, int branchId, int? afterDeviceId, int? limit, ClaimsPrincipal user,
        HttpResponse response, PostgreSqlDeviceDirectory devices, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (afterDeviceId is < 1 || limit is < 1 or > 100)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Cihaz sayfa bilgisi geçersiz");
        }

        var result = await devices.ListAsync(DemoBranchAccess.Actor(user, companyId, branchId), afterDeviceId ?? 0, limit ?? 40,
            cancellationToken);
        return result is null ? Results.Forbid() : Results.Ok(result);
    }

    private static async Task<IResult> ReadHistoryAsync(int companyId, int branchId, int deviceId, int? limit, DateTimeOffset? beforeReceivedAt,
        int? beforeId, ClaimsPrincipal user, HttpResponse response, PostgreSqlDeviceDirectory devices, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (deviceId < 1)
        {
            return Results.NotFound();
        }
        if (limit is < 1 or > 100 || beforeId is < 1 || beforeId.HasValue != beforeReceivedAt.HasValue)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Servis geçmişi sayfa bilgisi geçersiz");
        }

        var cursor = beforeReceivedAt is { } time && beforeId is { } id ? new IntakeQueueCursor(time, id) : null;
        var result = await devices.ReadHistoryAsync(DemoBranchAccess.Actor(user, companyId, branchId), deviceId, cursor, limit ?? 40,
            cancellationToken);
        if (!result.Allowed)
        {
            return Results.Forbid();
        }

        return result.History is { } history ? Results.Ok(history) : Results.NotFound();
    }
}
