using System.Net.Http.Headers;
using System.Security.Claims;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

/// <summary>
/// ADR-001, 3. dilim: şube yöneticisinin personel ve rol yönetimi ile personelin kendi parolasını değiştirmesi.
/// Yalnız PostgreSQL profilinde eşlenir. Yanıtlarda parola, parola özeti veya oturum anahtarı yer almaz.
/// </summary>
internal static class StaffAdministrationEndpoints
{
    public const string ManageStaff = "staff.manage";
    public const string PasswordRoute = "/api/auth/password";
    private const string StaffRoute = "/api/companies/{companyId:int}/branches/{branchId:int}/staff";

    public static void Map(WebApplication app)
    {
        app.MapGet(StaffRoute, ListAsync).RequireAuthorization(ManageStaff);
        app.MapPost(StaffRoute, AddAsync).RequireAuthorization(ManageStaff);
        app.MapPut(StaffRoute + "/{staffId}/roles", SetRolesAsync).RequireAuthorization(ManageStaff);
        app.MapPut(StaffRoute + "/{staffId}/active", SetActiveAsync).RequireAuthorization(ManageStaff);
        app.MapPost(StaffRoute + "/{staffId}/password", ResetPasswordAsync).RequireAuthorization(ManageStaff);
        app.MapPost(PasswordRoute, ChangeOwnPasswordAsync).RequireAuthorization().RequireRateLimiting(StaffSessionEndpoints.SignInLimit);
    }

    private static async Task<IResult> ListAsync(int companyId, int branchId, ClaimsPrincipal user, HttpResponse response,
        PostgreSqlStaffAdministration staff, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        return Results.Ok(await staff.ListAsync(DemoBranchAccess.Actor(user, companyId, branchId), cancellationToken));
    }

    private static async Task<IResult> AddAsync(int companyId, int branchId, AddStaffRequest? request, ClaimsPrincipal user,
        PostgreSqlStaffAdministration staff, CancellationToken cancellationToken)
    {
        if (request is not { StaffId: { } staffId, Roles: { } roles, Password: { } password })
        {
            return Problem(StaffChange.Invalid("Personel kodu, roller ve ilk parola gerekli."));
        }

        var change = await staff.AddAsync(DemoBranchAccess.Actor(user, companyId, branchId), staffId, roles, password,
            request.DisplayName, cancellationToken);
        return change == StaffChange.Done ? Results.Created($"/api/companies/{companyId}/branches/{branchId}/staff/{staffId}", null) : Problem(change);
    }

    private static async Task<IResult> SetRolesAsync(int companyId, int branchId, string staffId, SetRolesRequest? request,
        ClaimsPrincipal user, PostgreSqlStaffAdministration staff, CancellationToken cancellationToken) =>
        request is not { Roles: { } roles }
            ? Problem(StaffChange.Invalid("Rol listesi gerekli."))
            : Problem(await staff.SetRolesAsync(DemoBranchAccess.Actor(user, companyId, branchId), staffId, roles, request.DisplayName,
                cancellationToken));

    private static async Task<IResult> SetActiveAsync(int companyId, int branchId, string staffId, SetActiveRequest? request,
        ClaimsPrincipal user, PostgreSqlStaffAdministration staff, CancellationToken cancellationToken) =>
        request is not { Active: { } active }
            ? Problem(StaffChange.Invalid("Etkinlik durumu gerekli."))
            : Problem(await staff.SetActiveAsync(DemoBranchAccess.Actor(user, companyId, branchId), staffId, active, cancellationToken));

    private static async Task<IResult> ResetPasswordAsync(int companyId, int branchId, string staffId, PasswordRequest? request,
        ClaimsPrincipal user, HttpResponse response, PostgreSqlStaffAdministration staff, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        return request is not { NewPassword: { } password }
            ? Problem(StaffChange.Invalid("Yeni parola gerekli."))
            : Problem(await staff.ResetPasswordAsync(DemoBranchAccess.Actor(user, companyId, branchId), staffId, password, cancellationToken));
    }

    private static async Task<IResult> ChangeOwnPasswordAsync(ChangePasswordRequest? request, HttpContext context,
        PostgreSqlStaffSessions sessions, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (request is not { CurrentPassword: { } current, NewPassword: { } next } ||
            !AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var header) || header.Parameter is not { } token)
        {
            return Problem(StaffChange.Invalid("Mevcut ve yeni parola gerekli."));
        }

        return await sessions.ChangePasswordAsync(token, current, next, context.Connection.RemoteIpAddress, cancellationToken) switch
        {
            PasswordChangeResult.Changed => Results.NoContent(),
            PasswordChangeResult.WeakPassword => Problem(StaffChange.Invalid(FormattableString.Invariant(
                $"Yeni parola {PostgreSqlStaffSessions.MinimumPasswordLength}–{PostgreSqlStaffSessions.MaximumPasswordLength} karakter olmalıdır."))),
            _ => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Mevcut parola hatalı veya oturum parola ile açılmamış")
        };
    }

    private static IResult Problem(StaffChange change) =>
        change.Problem is null ? Results.NoContent() : Results.Problem(statusCode: change.StatusCode, title: change.Problem);

    internal sealed record AddStaffRequest(string? StaffId, string[]? Roles, string? Password, string? DisplayName);

    internal sealed record SetRolesRequest(string[]? Roles, string? DisplayName);

    internal sealed record SetActiveRequest(bool? Active);

    internal sealed record PasswordRequest(string? NewPassword);

    internal sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
}
