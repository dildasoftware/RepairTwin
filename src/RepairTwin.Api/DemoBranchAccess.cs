using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

internal static class DemoBranchAccess
{
    public const string PolicyName = "E1BranchIntake";
    public const string CreateIntake = "intake.create";
    public const string StartInspection = "intake.inspect";
    public const string CompleteRepair = "intake.repair.complete";
    public const string Deliver = "intake.deliver";
    public const string ReturnForRepair = "intake.rework";
    public const string EditServiceState = "E2EditServiceState";
    public const string ReadAcceptanceAudit = "intake.audit.read";
    public const string ReadQueue = "intake.queue.read";
    public const string PlanWorkOrder = "work_order.plan";
    public const string ReadWorkOrderHistory = "work_order.history.read";
    public const string ReadAssignedQueue = "work_order.assigned.read";
    public const string ReadQuality = "intake.quality.read";
    public const string RecordQuality = "intake.quality.record";
    public const string ReadInventory = "inventory.read";
    public const string AllocateInventory = "inventory.allocate";
    public const string CloseIntake = "intake.close";
    public const string ReadQuotes = "quote.read";
    public const string SubmitQuote = "quote.submit";
    public const string DecideQuote = "quote.decide";
    public const string ReadOperations = "operations.read";
    public const string ReadCustomers = "customer.read";

    public static async Task<bool> MatchesRouteAsync(AuthorizationHandlerContext context, string? permission = null)
    {
        if (context.Resource is not HttpContext http ||
            !int.TryParse(http.GetRouteValue("companyId")?.ToString(), CultureInfo.InvariantCulture, out var companyId) ||
            !int.TryParse(http.GetRouteValue("branchId")?.ToString(), CultureInfo.InvariantCulture, out var branchId) ||
            context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } staffId)
        {
            return false;
        }

        var actor = new DemoIntakeActor(companyId, branchId, staffId);
        if (permission is not null)
        {
            var postgres = http.RequestServices.GetRequiredService<PostgreSqlDemoBranchIntake>();
            return await postgres.HasPermissionAsync(actor, permission, http.RequestAborted);
        }

        var intake = http.RequestServices.GetRequiredService<IDemoBranchIntake>();
        return await intake.HasAccessAsync(actor, http.RequestAborted);
    }

    public static DemoIntakeActor Actor(ClaimsPrincipal user, int companyId, int branchId) =>
        new(companyId, branchId, user.FindFirstValue(ClaimTypes.NameIdentifier) ??
            throw new InvalidOperationException("Kimliği doğrulanmış personel kaydı bulunamadı."));
}
