using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>T2, 1. dilim: girişsiz müşteri takip bağlantısı.</summary>
public sealed class PostgreSqlTrackingLinkTests
{
    private const int PublicPermitsPerMinute = 30; // TrackingLinkEndpoints.PublicPermitsPerMinute
    private const string Fault = "Sentetik takip arızası: ekran titriyor";

    [PostgreSqlFact]
    public async Task CustomerSeesOnlyStatusAndDatesThroughAnUnguessableRevocableLink()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var staff = logins.Single(login => login.StaffId == "e1-staff-1-1");
        var otherBranch = logins.Single(login => login.StaffId == "e1-staff-1-2");
        var trackingNumber = await AcceptAsync(endpoint, staff);
        var linksRoute = $"/api/companies/{staff.CompanyId}/branches/{staff.BranchId}/service-requests/{trackingNumber}/tracking-links";

        using var anonymous = new HttpClient { BaseAddress = endpoint };
        using (var unauthenticated = await anonymous.PostAsync(linksRoute, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        }

        using var otherStaff = Authorized(endpoint, otherBranch);
        using (var crossBranch = await otherStaff.PostAsync(
            $"/api/companies/{otherBranch.CompanyId}/branches/{otherBranch.BranchId}/service-requests/{trackingNumber}/tracking-links", null))
        {
            Assert.Equal(HttpStatusCode.NotFound, crossBranch.StatusCode);
        }

        using var http = Authorized(endpoint, staff);
        using var issued = await http.PostAsync(linksRoute, null);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        Assert.Equal("no-store", issued.Headers.CacheControl?.ToString());
        var link = await issued.Content.ReadFromJsonAsync<JsonElement>();
        var path = link.GetProperty("path").GetString()!;
        Assert.Matches("^/t/[A-Za-z0-9_-]{43}$", path);
        var expiresAt = link.GetProperty("expiresAt").GetDateTimeOffset();
        Assert.InRange(expiresAt - DateTimeOffset.UtcNow, TimeSpan.FromDays(29.9), TimeSpan.FromDays(30.1));

        using var second = await http.PostAsync(linksRoute, null);
        var secondPath = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString();
        Assert.NotEqual(path, secondPath);

        using var view = await anonymous.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        Assert.Equal("no-store", view.Headers.CacheControl?.ToString());
        Assert.Equal("no-referrer", Assert.Single(view.Headers.GetValues("Referrer-Policy")));
        var body = await view.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        Assert.Equal(trackingNumber, json.RootElement.GetProperty("trackingNumber").GetString());
        Assert.Equal("Received", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(["trackingNumber", "status", "receivedAt", "history"],
            json.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.DoesNotContain("Sentetik takip", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("E1 Demo", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("e1-staff", body, StringComparison.OrdinalIgnoreCase);

        // Anahtarın kendisi veritabanında tutulmaz.
        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            await using var stored = new NpgsqlCommand("SELECT count(*) FILTER (WHERE token_sha256 = sha256(convert_to($1, 'UTF8'))), count(*) FILTER (WHERE strpos(t::text, $1) > 0) FROM repairtwin_e1.customer_tracking_links t", connection);
            stored.Parameters.Add(new NpgsqlParameter { Value = path[3..] });
            await using var counts = await stored.ExecuteReaderAsync();
            Assert.True(await counts.ReadAsync());
            Assert.Equal(1L, counts.GetInt64(0));
            Assert.Equal(0L, counts.GetInt64(1));
        }

        using (var unknown = await anonymous.GetAsync("/t/" + new string('A', 43)))
        using (var malformed = await anonymous.GetAsync("/t/kisa"))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, malformed.StatusCode);
        }

        using var revoked = await http.DeleteAsync(linksRoute);
        Assert.Equal(2, (await revoked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("revoked").GetInt32());
        using var afterRevoke = await anonymous.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, afterRevoke.StatusCode);
    }

    [PostgreSqlFact]
    public async Task ExpiredLinksAreRejectedAndPublicReadsAreRateLimited()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var staff = logins.Single(login => login.StaffId == "e1-staff-1-1");
        var trackingNumber = await AcceptAsync(endpoint, staff);
        using var http = Authorized(endpoint, staff);
        using var issued = await http.PostAsync(
            $"/api/companies/{staff.CompanyId}/branches/{staff.BranchId}/service-requests/{trackingNumber}/tracking-links", null);
        var path = (await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;

        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            await using var expire = new NpgsqlCommand(
                "UPDATE repairtwin_e1.customer_tracking_links SET created_at = now() - interval '31 days', expires_at = now() - interval '1 day'", connection);
            Assert.Equal(1, await expire.ExecuteNonQueryAsync());
        }

        using var anonymous = new HttpClient { BaseAddress = endpoint };
        using (var expired = await anonymous.GetAsync(path))
        {
            Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        }

        for (var attempt = 2; attempt <= PublicPermitsPerMinute; attempt++)
        {
            using var allowed = await anonymous.GetAsync("/t/" + new string('B', 43));
            Assert.Equal(HttpStatusCode.NotFound, allowed.StatusCode);
        }

        using var limited = await anonymous.GetAsync("/t/" + new string('B', 43));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
    }

    [PostgreSqlFact]
    public async Task DesktopClientIssuesLinkAndCustomerSeesPlainTurkishPage()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var staff = logins.Single(login => login.StaffId == "e1-staff-1-1");
        var trackingNumber = await AcceptAsync(endpoint, staff);
        using var client = new CentralIntakeClient(endpoint, staff.CompanyId, staff.BranchId, staff.Token);

        var link = await client.CreateTrackingLinkAsync(trackingNumber);
        Assert.Equal(endpoint.GetLeftPart(UriPartial.Authority), link.Address.GetLeftPart(UriPartial.Authority));
        Assert.Matches("^/t/[A-Za-z0-9_-]{43}$", link.Address.AbsolutePath);

        using var browser = new HttpClient();
        browser.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        using (var page = await browser.GetAsync(link.Address))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
            var csp = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
            Assert.StartsWith("default-src 'none'; style-src 'sha256-", csp);
            Assert.DoesNotContain("unsafe", csp);
            var html = await page.Content.ReadAsStringAsync();
            Assert.Contains(trackingNumber, html);
            Assert.Contains("Cihazınız teslim alındı", html);
            Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Sentetik takip", html);
            Assert.DoesNotContain("e1-staff", html);
        }

        Assert.Equal(1, await client.RevokeTrackingLinksAsync(trackingNumber));
        Assert.Equal(0, await client.RevokeTrackingLinksAsync(trackingNumber));
        using var revoked = await browser.GetAsync(link.Address);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        Assert.Equal("text/html", revoked.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Bağlantı geçersiz", await revoked.Content.ReadAsStringAsync());
    }

    private static HttpClient Authorized(Uri endpoint, DemoBranchLogin login)
    {
        var http = new HttpClient { BaseAddress = endpoint };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return http;
    }

    private static async Task<string> AcceptAsync(Uri endpoint, DemoBranchLogin login)
    {
        using var http = Authorized(endpoint, login);
        var route = $"/api/companies/{login.CompanyId}/branches/{login.BranchId}/service-requests";
        using var response = await http.PostAsJsonAsync(route, new { deviceId = login.DeviceId, faultDescription = Fault });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return Assert.IsType<Uri>(response.Headers.Location).OriginalString[(route.Length + 1)..];
    }
}
