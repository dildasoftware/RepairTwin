using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace RepairTwin.Api;

internal static class DemoBranchAccess
{
    public const string PolicyName = "E1BranchIntake";
    public static async Task<bool> MatchesRouteAsync(AuthorizationHandlerContext context)
    {
        if (context.Resource is not HttpContext http ||
            !int.TryParse(http.GetRouteValue("companyId")?.ToString(), CultureInfo.InvariantCulture, out var companyId) ||
            !int.TryParse(http.GetRouteValue("branchId")?.ToString(), CultureInfo.InvariantCulture, out var branchId) ||
            context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } staffId)
        {
            return false;
        }

        var intake = http.RequestServices.GetRequiredService<IDemoBranchIntake>();
        return await intake.HasAccessAsync(new DemoIntakeActor(companyId, branchId, staffId), http.RequestAborted);
    }

    public static DemoIntakeActor Actor(ClaimsPrincipal user, int companyId, int branchId) =>
        new(companyId, branchId, user.FindFirstValue(ClaimTypes.NameIdentifier) ??
            throw new InvalidOperationException("Kimliği doğrulanmış personel kaydı bulunamadı."));
}
