using System.Globalization;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

/// <summary>Personel girişi ve çıkışı (ADR-001). Yalnızca PostgreSQL profilinde eşlenir.</summary>
internal static class StaffSessionEndpoints
{
    public const string Route = "/api/auth/sessions";
    public const int SignInPermitsPerMinute = 20;
    internal const string SignInLimit = "staff-sign-in";

    /// <summary>
    /// Giriş denemeleri istemci adresi başına dakikada <see cref="SignInPermitsPerMinute"/> ile sınırlanır (ADR-001, 3. dilim).
    /// Hesap kilidi tek hesabı korur; bu sınır aynı adresten çok hesaba yayılan denemeleri yavaşlatır.
    /// Sayaçlar süreç içidir; vekil sunucu arkasında gerçek istemci adresi iletilmeden kullanılmamalıdır.
    /// </summary>
    public static void AddSignInRateLimit(IServiceCollection services) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (context, _) =>
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers.RetryAfter =
                    ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            }

            return ValueTask.CompletedTask;
        };
        TrackingLinkEndpoints.AddPublicRateLimit(options);
        options.AddPolicy(SignInLimit, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = SignInPermitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    });

    public static void Map(WebApplication app)
    {
        app.MapPost(Route, SignInAsync).AllowAnonymous().RequireRateLimiting(SignInLimit);
        app.MapDelete(Route + "/current", SignOutAsync).RequireAuthorization();
    }

    private static async Task<IResult> SignInAsync(SignInRequest? request, HttpContext context, PostgreSqlStaffSessions sessions,
        CancellationToken cancellationToken)
    {
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        if (request is not { CompanyId: > 0, BranchId: > 0, StaffId: { Length: > 0 and <= 128 } staffId, Password: { } password })
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Giriş bilgileri eksik veya geçersiz");
        }

        var session = await sessions.SignInAsync(request.CompanyId, request.BranchId, staffId, password,
            context.Connection.RemoteIpAddress, cancellationToken);
        // Bilinmeyen kullanıcı, yanlış parola, pasif üyelik ve kilitli hesap aynı yanıtı alır.
        return session is null
            ? Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Kullanıcı adı veya parola hatalı")
            : Results.Ok(new SignInResponse(session.Token, session.ExpiresAt));
    }

    private static async Task<IResult> SignOutAsync(HttpRequest request, PostgreSqlStaffSessions sessions, CancellationToken cancellationToken)
    {
        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) || header.Parameter is not { } token)
        {
            return Results.Unauthorized();
        }

        await sessions.RevokeAsync(token, request.HttpContext.Connection.RemoteIpAddress, cancellationToken);
        return Results.NoContent();
    }

    internal sealed record SignInRequest(int CompanyId, int BranchId, string? StaffId, string? Password);

    internal sealed record SignInResponse(string Token, DateTimeOffset ExpiresAt);
}
