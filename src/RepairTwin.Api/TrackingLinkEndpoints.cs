using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Core;

namespace RepairTwin.Api;

/// <summary>
/// T2, 1. dilim: müşteriye verilen girişsiz takip bağlantısı. Personel bağlantı açar ve iptal eder; müşteri yalnız
/// durum ve tarihleri görür. Müşteri adı, iletişim, cihaz, arıza, onarım notu ve kapanış gerekçesi gösterilmez.
/// </summary>
internal static class TrackingLinkEndpoints
{
    public const string PublicRoute = "/t";
    public const int PublicPermitsPerMinute = 30;
    private const string PublicLimit = "public-tracking";
    private const string LinksRoute = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/tracking-links";

    public static void AddPublicRateLimit(RateLimiterOptions options) => options.AddPolicy(PublicLimit, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = PublicPermitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public static void Map(WebApplication app)
    {
        app.MapPost(LinksRoute, IssueAsync).RequireAuthorization(DemoBranchAccess.CreateIntake);
        app.MapDelete(LinksRoute, RevokeAsync).RequireAuthorization(DemoBranchAccess.CreateIntake);
        app.MapGet(PublicRoute + "/{token}", ReadAsync).AllowAnonymous().RequireRateLimiting(PublicLimit);
    }

    private static async Task<IResult> IssueAsync(int companyId, int branchId, string trackingNumber, ClaimsPrincipal user,
        HttpResponse response, PostgreSqlTrackingLinks links, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        var issued = await links.IssueAsync(DemoBranchAccess.Actor(user, companyId, branchId), trackingNumber, cancellationToken);
        return issued is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı")
            : Results.Ok(new TrackingLinkResponse(PublicRoute + "/" + issued.Token, issued.ExpiresAt));
    }

    private static async Task<IResult> RevokeAsync(int companyId, int branchId, string trackingNumber, ClaimsPrincipal user,
        PostgreSqlTrackingLinks links, CancellationToken cancellationToken)
    {
        var revoked = await links.RevokeAllAsync(DemoBranchAccess.Actor(user, companyId, branchId), trackingNumber, cancellationToken);
        return Results.Ok(new TrackingLinkRevocation(revoked));
    }

    private static async Task<IResult> ReadAsync(string token, HttpRequest request, HttpResponse response, PostgreSqlTrackingLinks links,
        IDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        var wantsPage = request.GetTypedHeaders().Accept.Any(type => type.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase));
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.Vary = "Accept";
        var target = await links.ResolveAsync(token, cancellationToken);
        var details = target is { } found ? await intake.FindAsync(found.Actor, found.TrackingNumber, cancellationToken) : null;
        // Bilinmeyen, süresi dolmuş, iptal edilmiş ve artık okunamayan bağlantı aynı yanıtı alır.
        if (wantsPage)
        {
            response.Headers.ContentSecurityPolicy = TrackingPage.ContentSecurityPolicy;
            response.Headers["X-Frame-Options"] = "DENY";
            return details is null
                ? Results.Content(TrackingPage.NotFound(), "text/html; charset=utf-8", statusCode: StatusCodes.Status404NotFound)
                : Results.Content(TrackingPage.Render(details), "text/html; charset=utf-8");
        }

        return details is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Takip bağlantısı geçersiz veya süresi dolmuş")
            : Results.Ok(new PublicTrackingView(details.TrackingNumber, details.Status, details.ReceivedAt,
                details.History.Select(step => new PublicTrackingStep(step.Status, step.ChangedAt)).ToList()));
    }
}

internal sealed record TrackingLinkResponse(string Path, DateTimeOffset ExpiresAt);

internal sealed record TrackingLinkRevocation(int Revoked);

internal sealed record PublicTrackingView(string TrackingNumber, ServiceStatus Status, DateTimeOffset ReceivedAt,
    IReadOnlyList<PublicTrackingStep> History);

internal sealed record PublicTrackingStep(ServiceStatus Status, DateTimeOffset ChangedAt);
