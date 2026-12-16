using System.Net.Http.Headers;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

/// <summary>Personel girişi ve çıkışı (ADR-001). Yalnızca PostgreSQL profilinde eşlenir.</summary>
internal static class StaffSessionEndpoints
{
    public const string Route = "/api/auth/sessions";

    public static void Map(WebApplication app)
    {
        app.MapPost(Route, SignInAsync).AllowAnonymous();
        app.MapDelete(Route + "/current", SignOutAsync).RequireAuthorization();
    }

    private static async Task<IResult> SignInAsync(SignInRequest? request, HttpResponse response, PostgreSqlStaffSessions sessions,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (request is not { CompanyId: > 0, BranchId: > 0, StaffId: { Length: > 0 and <= 128 } staffId, Password: { } password })
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Giriş bilgileri eksik veya geçersiz");
        }

        var session = await sessions.SignInAsync(request.CompanyId, request.BranchId, staffId, password, cancellationToken);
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

        await sessions.RevokeAsync(token, cancellationToken);
        return Results.NoContent();
    }

    internal sealed record SignInRequest(int CompanyId, int BranchId, string? StaffId, string? Password);

    internal sealed record SignInResponse(string Token, DateTimeOffset ExpiresAt);
}
