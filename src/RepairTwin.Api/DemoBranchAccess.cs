using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using RepairTwin.Application;
using RepairTwin.Data;

namespace RepairTwin.Api;

internal static class DemoBranchAccess
{
    public const string PolicyName = "E1BranchIntake";
    public const string ScopeClaim = "repairtwin:branch-scope";

    public static string ScopeValue(int companyId, int branchId) => FormattableString.Invariant($"{companyId}/{branchId}");

    public static bool MatchesRoute(AuthorizationHandlerContext context) =>
        context.Resource is HttpContext http &&
        int.TryParse(http.GetRouteValue("companyId")?.ToString(), CultureInfo.InvariantCulture, out var companyId) &&
        int.TryParse(http.GetRouteValue("branchId")?.ToString(), CultureInfo.InvariantCulture, out var branchId) &&
        context.User.HasClaim(ScopeClaim, ScopeValue(companyId, branchId));
}

internal sealed class DemoBranchIntake(DemoBranchDirectory directory, RepairTwinDbContext db, TimeProvider clock)
{
    public ServiceIntake ForBranch(int companyId, int branchId) =>
        new(new SqliteServiceRequestStore(db, directory.DeviceIdFor(companyId, branchId)), clock);
}
