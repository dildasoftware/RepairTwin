using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using RepairTwin.Api.PostgreSql;

namespace RepairTwin.Api;

internal sealed class DemoBranchAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    DemoBranchDirectory directory) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "E1SyntheticBearer";
    public const string CompanyClaim = "repairtwin:company";
    public const string BranchClaim = "repairtwin:branch";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var values = Request.Headers.Authorization;
        if (values.Count == 0)
        {
            return AuthenticateResult.NoResult();
        }

        if (values.Count != 1 || !AuthenticationHeaderValue.TryParse(values[0], out var header) ||
            !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) || header.Parameter is not { } token)
        {
            return AuthenticateResult.Fail("Geçersiz kimlik.");
        }

        if (directory.Authenticate(token) is { } login)
        {
            // Demo jetonları eski davranışı korur: personelin üyeliği olan her şubede geçerlidir.
            return Success(login.StaffId);
        }

        // Kalıcı personel oturumları yalnızca PostgreSQL profilinde vardır (ADR-001).
        if (Context.RequestServices.GetService<PostgreSqlStaffSessions>() is { } sessions &&
            await sessions.AuthenticateAsync(token, Context.RequestAborted) is { } session)
        {
            return Success(
                session.StaffId,
                new Claim(CompanyClaim, session.CompanyId.ToString(CultureInfo.InvariantCulture)),
                new Claim(BranchClaim, session.BranchId.ToString(CultureInfo.InvariantCulture)));
        }

        return AuthenticateResult.Fail("Geçersiz kimlik.");
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        return base.HandleChallengeAsync(properties);
    }

    private AuthenticateResult Success(string staffId, params Claim[] scope)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, staffId), .. scope], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
