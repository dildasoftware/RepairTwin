using System.Security.Claims;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

internal static class OperationsSummaryEndpoints
{
    public static void Map(WebApplication app) =>
        app.MapGet("/api/companies/{companyId:int}/branches/{branchId:int}/operations/summary", ReadAsync)
            .RequireAuthorization(DemoBranchAccess.ReadOperations);

    private static async Task<IResult> ReadAsync(int companyId, int branchId, ClaimsPrincipal user, HttpResponse response,
        PostgreSqlOperationsSummary summaries, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        var summary = await summaries.ReadAsync(DemoBranchAccess.Actor(user, companyId, branchId), cancellationToken);
        return summary is null ? Results.Forbid() : Results.Ok(summary);
    }
}
