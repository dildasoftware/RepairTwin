using System.Security.Claims;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

internal static class WorkshopEndpoints
{
    public static void Map(WebApplication app) =>
        app.MapGet("/api/companies/{companyId:int}/branches/{branchId:int}/workshop/technicians", ListTechniciansAsync)
            .RequireAuthorization(DemoBranchAccess.PlanWorkOrder);

    private static async Task<IResult> ListTechniciansAsync(int companyId, int branchId, ClaimsPrincipal user,
        HttpResponse response, PostgreSqlWorkshop workshop, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var technicians = await workshop.ListTechniciansAsync(actor, cancellationToken);
        return technicians is null ? Results.Forbid() : Results.Ok(technicians);
    }
}
