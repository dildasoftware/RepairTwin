using System.Globalization;
using System.Security.Claims;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api;

internal static class WorkOrderPlanEndpoints
{
    private const string Route = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/work-order";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, GetAsync).RequireAuthorization(DemoBranchAccess.PlanWorkOrder);
        app.MapPut(Route, AssignAsync).RequireAuthorization(DemoBranchAccess.PlanWorkOrder);
        app.MapGet(Route + "/history", ReadHistoryAsync).RequireAuthorization(DemoBranchAccess.ReadWorkOrderHistory);
    }

    private static async Task<IResult> ReadHistoryAsync(int companyId, int branchId, string trackingNumber, int? limit,
        int? beforeRevision, ClaimsPrincipal user, PostgreSqlWorkOrderPlans plans, HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (limit is < 1 or > 50 || beforeRevision is < 1)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir geçmiş sayfası ve sürüm girin");
        }
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }

        var history = await plans.ReadHistoryAsync(DemoBranchAccess.Actor(user, companyId, branchId), requestId,
            limit ?? 20, beforeRevision, cancellationToken);
        if (!history.Allowed)
        {
            return Results.Forbid();
        }

        return history.Page is { } page ? Results.Ok(page) : Results.NotFound();
    }

    private static async Task<IResult> GetAsync(int companyId, int branchId, string trackingNumber, ClaimsPrincipal user,
        PostgreSqlWorkOrderPlans plans, HttpResponse response, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }

        var entry = await plans.ReadAsync(DemoBranchAccess.Actor(user, companyId, branchId), requestId, cancellationToken);
        if (!entry.Allowed)
        {
            return Results.Forbid();
        }
        if (!entry.Exists)
        {
            return Results.NotFound();
        }
        if (entry.Order is null)
        {
            return Results.NoContent();
        }

        response.Headers.ETag = Tag(requestId, entry.Order.Revision);
        return Results.Ok(entry.Order);
    }

    private static async Task<IResult> AssignAsync(int companyId, int branchId, string trackingNumber, AssignWorkOrder plan,
        ClaimsPrincipal user, PostgreSqlWorkOrderPlans plans, HttpContext http, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }
        if (plan.TechnicianId <= 0 || !Enum.IsDefined(plan.Priority))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli teknisyen ve öncelik gerekir");
        }

        var error = ValidatePrecondition(http.Request, requestId, out var expectedRevision);
        if (error is not null)
        {
            return error;
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var result = await plans.AssignAsync(actor, requestId, expectedRevision, plan, cancellationToken);
        if (result.Order is not { } assigned)
        {
            return result.Outcome switch
            {
                WorkOrderPlanOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed,
                    title: "İş emri sürümü değişti"),
                WorkOrderPlanOutcome.MissingTechnician => Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "Seçilen teknisyen bu şubede atamaya uygun değil"),
                WorkOrderPlanOutcome.RepairCompleted => Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "Onarımı biten iş emri yeniden atanamaz"),
                WorkOrderPlanOutcome.Closed => Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "Kapanan kaydın ataması değiştirilemez"),
                _ => Results.NotFound()
            };
        }

        http.Response.Headers.ETag = Tag(requestId, assigned.Revision);
        return expectedRevision == 0
            ? Results.Created(FormattableString.Invariant($"/api/companies/{companyId}/branches/{branchId}/service-requests/{assigned.TrackingNumber}/work-order"), assigned)
            : Results.Ok(assigned);
    }

    private static IResult? ValidatePrecondition(HttpRequest request, int requestId, out int revision)
    {
        revision = 0;
        var hasMatch = request.Headers.TryGetValue("If-Match", out var match);
        var hasNoneMatch = request.Headers.TryGetValue("If-None-Match", out var noneMatch);
        if (!hasMatch && !hasNoneMatch)
        {
            return Results.Problem(statusCode: StatusCodes.Status428PreconditionRequired, title: "İş emri için sürüm koşulu gerekir");
        }
        if (!hasMatch && noneMatch.Count == 1 && noneMatch[0]?.Trim() == "*")
        {
            return null;
        }
        if (!hasNoneMatch && match.Count == 1 && TryParseTag(match[0], out var taggedId, out var taggedRevision))
        {
            revision = taggedId == requestId ? taggedRevision : -1;
            return null;
        }

        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir iş emri sürüm koşulu kullanın");
    }

    private static bool TryParseTag(string? value, out int requestId, out int revision)
    {
        requestId = 0;
        revision = 0;
        var text = value.AsSpan().Trim();
        if (!text.StartsWith("\"wo-", StringComparison.Ordinal) || text.Length < 9 || text[^1] != '"')
        {
            return false;
        }

        var separator = text.IndexOf("-v", StringComparison.Ordinal);
        return separator > 4 && separator < text.Length - 3 &&
            int.TryParse(text[4..separator], NumberStyles.None, CultureInfo.InvariantCulture, out requestId) && requestId > 0 &&
            int.TryParse(text[(separator + 2)..^1], NumberStyles.None, CultureInfo.InvariantCulture, out revision) && revision > 0 &&
            text.SequenceEqual(Tag(requestId, revision));
    }

    private static string Tag(int requestId, int revision) => FormattableString.Invariant($"\"wo-{requestId}-v{revision}\"");
}
