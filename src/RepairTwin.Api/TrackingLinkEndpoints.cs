using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;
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
    public const int DecisionPermitsPerMinute = 10;
    private const string PublicLimit = "public-tracking";
    private const string DecisionLimit = "public-quote-decision";
    private const string LinksRoute = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/tracking-links";

    public static void AddPublicRateLimit(RateLimiterOptions options)
    {
        options.AddPolicy(PublicLimit, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = PublicPermitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        // Karar yazan uç daha sıkı sınırlanır; okuma sınırından bağımsızdır.
        options.AddPolicy(DecisionLimit, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = DecisionPermitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }

    public static void Map(WebApplication app)
    {
        app.MapPost(LinksRoute, IssueAsync).RequireAuthorization(DemoBranchAccess.CreateIntake);
        app.MapDelete(LinksRoute, RevokeAsync).RequireAuthorization(DemoBranchAccess.CreateIntake);
        app.MapGet(PublicRoute + "/{token}", ReadAsync).AllowAnonymous().RequireRateLimiting(PublicLimit);
        app.MapGet(PublicRoute + "/{token}/quote", ReadQuoteAsync).AllowAnonymous().RequireRateLimiting(PublicLimit);
        app.MapPost(PublicRoute + "/{token}/quote/{version:int}/decision", DecideJsonAsync).AllowAnonymous().RequireRateLimiting(DecisionLimit)
            .DisableAntiforgery();
        app.MapPost(PublicRoute + "/{token}/teklif/{version:int}", DecideFormAsync).AllowAnonymous().RequireRateLimiting(DecisionLimit)
            .DisableAntiforgery();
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
        IDemoBranchIntake intake, PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        var wantsPage = request.GetTypedHeaders().Accept.Any(type => type.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase));
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.Vary = "Accept";
        var target = await links.ResolveAsync(token, cancellationToken);
        var details = target is { } found ? await intake.FindAsync(found.Reader, found.TrackingNumber, cancellationToken) : null;
        // Bilinmeyen, süresi dolmuş, iptal edilmiş ve artık okunamayan bağlantı aynı yanıtı alır.
        if (wantsPage)
        {
            response.Headers.ContentSecurityPolicy = TrackingPage.ContentSecurityPolicy;
            response.Headers["X-Frame-Options"] = "DENY";
            return details is null
                ? Results.Content(TrackingPage.NotFound(), "text/html; charset=utf-8", statusCode: StatusCodes.Status404NotFound)
                : Results.Content(TrackingPage.Render(details, CustomerQuote(await quotes.ReadLatestForCustomerAsync(target!.Reader,
                    target.RequestId, cancellationToken), details.Status), PublicRoute + "/" + token), "text/html; charset=utf-8");
        }

        return details is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Takip bağlantısı geçersiz veya süresi dolmuş")
            : Results.Ok(new PublicTrackingView(details.TrackingNumber, details.Status, details.ReceivedAt,
                details.History.Select(step => new PublicTrackingStep(step.Status, step.ChangedAt)).ToList()));
    }

    private static async Task<IResult> ReadQuoteAsync(string token, HttpResponse response, PostgreSqlTrackingLinks links,
        IDemoBranchIntake intake, PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        SetPublicHeaders(response);
        var (target, details) = await ResolveAsync(token, links, intake, cancellationToken);
        if (target is null || details is null)
        {
            return NotFoundProblem();
        }

        var quote = CustomerQuote(await quotes.ReadLatestForCustomerAsync(target.Reader, target.RequestId, cancellationToken), details.Status);
        return quote is null ? Results.NoContent() : Results.Ok(quote);
    }

    private static async Task<IResult> DecideJsonAsync(string token, int version, PublicQuoteDecisionRequest? request, HttpResponse response,
        PostgreSqlTrackingLinks links, PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        SetPublicHeaders(response);
        if (request is not { Approved: { } approved })
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Onay veya ret seçimi gerekli");
        }

        var outcome = await DecideAsync(token, version, approved, links, quotes, cancellationToken);
        return outcome switch
        {
            QuoteWriteOutcome.Saved => Results.Ok(new PublicQuoteDecisionResult(version, approved)),
            QuoteWriteOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Teklif güncellendi; güncel teklifi inceleyin"),
            QuoteWriteOutcome.AlreadyDecided => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Bu teklif için karar zaten verildi"),
            QuoteWriteOutcome.Closed => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Bu servis kaydında artık teklif kararı verilemez"),
            _ => NotFoundProblem()
        };
    }

    private static async Task<IResult> DecideFormAsync(string token, int version, HttpRequest request, HttpResponse response,
        PostgreSqlTrackingLinks links, PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        SetPublicHeaders(response);
        response.Headers.ContentSecurityPolicy = TrackingPage.ContentSecurityPolicy;
        response.Headers["X-Frame-Options"] = "DENY";
        var form = request.HasFormContentType ? await request.ReadFormAsync(cancellationToken) : null;
        bool? approved = form?["karar"].ToString() switch { "onay" => true, "ret" => false, _ => null };
        if (approved is null)
        {
            return Results.Content(TrackingPage.DecisionResult("Seçim anlaşılamadı. Sayfaya dönüp yeniden deneyin.", PublicRoute + "/" + token),
                "text/html; charset=utf-8", statusCode: StatusCodes.Status400BadRequest);
        }

        var outcome = await DecideAsync(token, version, approved.Value, links, quotes, cancellationToken);
        var back = PublicRoute + "/" + token;
        return outcome switch
        {
            QuoteWriteOutcome.Saved => Results.Content(TrackingPage.DecisionResult(approved.Value
                ? "Teklifi onayladınız. Servis onarıma devam edecek." : "Teklifi reddettiniz. Servis sizinle iletişime geçecek.", back), "text/html; charset=utf-8"),
            QuoteWriteOutcome.Stale => Results.Content(TrackingPage.DecisionResult("Teklif bu arada güncellendi. Güncel teklifi inceleyip yeniden karar verin.", back),
                "text/html; charset=utf-8", statusCode: StatusCodes.Status409Conflict),
            QuoteWriteOutcome.AlreadyDecided or QuoteWriteOutcome.Closed => Results.Content(TrackingPage.DecisionResult(
                "Bu teklif için karar zaten kaydedilmiş veya artık karar verilemiyor.", back), "text/html; charset=utf-8", statusCode: StatusCodes.Status409Conflict),
            _ => Results.Content(TrackingPage.NotFound(), "text/html; charset=utf-8", statusCode: StatusCodes.Status404NotFound)
        };
    }

    private static async Task<QuoteWriteOutcome> DecideAsync(string token, int version, bool approved, PostgreSqlTrackingLinks links,
        PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        if (version < 1 || await links.ResolveAsync(token, cancellationToken) is not { } target)
        {
            return QuoteWriteOutcome.MissingOrder;
        }

        return (await quotes.DecideByCustomerAsync(target.Reader, target.LinkId, target.RequestId, version, approved, cancellationToken)).Outcome;
    }

    private static async Task<(TrackingTarget? Target, DemoIntakeDetails? Details)> ResolveAsync(string token, PostgreSqlTrackingLinks links,
        IDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        var target = await links.ResolveAsync(token, cancellationToken);
        return target is null ? (null, null) : (target, await intake.FindAsync(target.Reader, target.TrackingNumber, cancellationToken));
    }

    /// <summary>Müşteriye yalnız açık kayıttaki güncel teklif gösterilir; kapanmış veya teslim edilmiş kayıtta karar sunulmaz.</summary>
    private static PublicQuoteView? CustomerQuote(CentralQuote? quote, ServiceStatus status)
    {
        if (quote is null)
        {
            return null;
        }

        var open = status is ServiceStatus.UnderInspection or ServiceStatus.Rework or ServiceStatus.Received;
        return new PublicQuoteView(quote.Version, quote.CreatedAt,
            quote.Lines.Select(line => new PublicQuoteLine(line.Kind, line.Description, line.Quantity, line.UnitPriceMinor, line.TotalMinor)).ToList(),
            quote.TotalMinor, quote.CurrencyCode, quote.Decision?.Approved, quote.Decision?.RecordedAt, open && quote.Decision is null);
    }

    private static void SetPublicHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        response.Headers.XContentTypeOptions = "nosniff";
    }

    private static IResult NotFoundProblem() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Takip bağlantısı geçersiz veya süresi dolmuş");
}

internal sealed record TrackingLinkResponse(string Path, DateTimeOffset ExpiresAt);

internal sealed record TrackingLinkRevocation(int Revoked);

internal sealed record PublicTrackingView(string TrackingNumber, ServiceStatus Status, DateTimeOffset ReceivedAt,
    IReadOnlyList<PublicTrackingStep> History);

internal sealed record PublicTrackingStep(ServiceStatus Status, DateTimeOffset ChangedAt);

internal sealed record PublicQuoteView(int Version, DateTimeOffset CreatedAt, IReadOnlyList<PublicQuoteLine> Lines, long TotalMinor,
    string CurrencyCode, bool? Approved, DateTimeOffset? DecidedAt, bool CanDecide);

internal sealed record PublicQuoteLine(QuoteLineKind Kind, string Description, int Quantity, long UnitPriceMinor, long TotalMinor);

internal sealed record PublicQuoteDecisionRequest(bool? Approved);

internal sealed record PublicQuoteDecisionResult(int Version, bool Approved);
