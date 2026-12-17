using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>ADR-001 1. dilim: parola özeti, süreli ve iptal edilebilir oturum, şube bağlama ve hesap kilidi.</summary>
public sealed class PostgreSqlStaffSessionTests
{
    private const string SessionsPath = "/api/auth/sessions";
    // ADR-001 3. dilim: istemci adresi başına dakikada izin verilen giriş denemesi.
    private const int SignInPermitsPerMinute = 20;

    [Fact]
    public async Task SqliteProfileDoesNotExposeStaffSignIn()
    {
        var (host, _) = await ServiceIntakeDemo.CreateAsync();
        await using var app = host;
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        using var response = await http.PostAsJsonAsync(SessionsPath, SignIn(1, 1, "e1-staff-1-1", NewPassword()));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PasswordPolicyIsCheckedBeforeAnyDatabaseWork()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ServiceIntakeDemo.SetStaffPasswordAsync("Host=127.0.0.1;Database=repairtwin_e1_unused", "e1-staff-1-1", "kisa"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ServiceIntakeDemo.SetStaffPasswordAsync("Host=127.0.0.1;Database=repairtwin_e1_unused", "e1-staff-1-1", new string(' ', 20)));
    }

    [PostgreSqlFact]
    public async Task StaffSignInIssuesABranchBoundSessionThatIsStoredOnlyAsAHashAndCanBeRevoked()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        using var http = new HttpClient { BaseAddress = origin };
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-2", NewPassword());

        var stored = await ScalarAsync<string>(database, "SELECT password_hash FROM repairtwin_e1.staff_credentials WHERE staff_id = 'e1-staff-1-1'");
        Assert.DoesNotContain(password, stored, StringComparison.Ordinal);

        using var signIn = await http.PostAsJsonAsync(SessionsPath, SignIn(1, 1, "e1-staff-1-1", password));
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        Assert.True(signIn.Headers.CacheControl?.NoStore);
        var session = await signIn.Content.ReadFromJsonAsync<SessionBody>();
        Assert.NotNull(session);
        Assert.Matches("^[0-9A-F]{64}$", session.Token);
        Assert.InRange(session.ExpiresAt - DateTimeOffset.UtcNow, TimeSpan.FromHours(7.9), TimeSpan.FromHours(8.1));
        Assert.Equal(0L, await ScalarAsync<long>(database,
            $"SELECT count(*) FROM repairtwin_e1.staff_sessions WHERE encode(token_hash, 'hex') ILIKE '{session.Token}'"));
        var expectedHash = Convert.ToHexString(SHA256.HashData(Convert.FromHexString(session.Token)));
        Assert.Equal(1L, await ScalarAsync<long>(database,
            $"SELECT count(*) FROM repairtwin_e1.staff_sessions WHERE encode(token_hash, 'hex') ILIKE '{expectedHash}'"));

        using var desk = new CentralIntakeClient(origin, 1, 1, session.Token);
        Assert.Empty((await desk.ReadQueueAsync()).Items);
        using var otherBranch = new CentralIntakeClient(origin, 1, 2, session.Token);
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => otherBranch.ReadQueueAsync());

        using var signOut = new HttpRequestMessage(HttpMethod.Delete, SessionsPath + "/current");
        signOut.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await http.SendAsync(signOut)).StatusCode);
        await AssertStatusAsync(HttpStatusCode.Unauthorized, () => desk.ReadQueueAsync());
    }

    [PostgreSqlFact]
    public async Task FailuresShareOneAnswerAndRepeatedWrongPasswordsLockTheAccount()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);

        var unknown = await FailureTitleAsync(http, SignIn(1, 1, "olmayan-personel", password));
        var otherBranch = await FailureTitleAsync(http, SignIn(1, 2, "e1-staff-1-1", password));
        var noCredential = await FailureTitleAsync(http, SignIn(1, 2, "e1-staff-1-2", password));
        Assert.Equal(unknown, otherBranch);
        Assert.Equal(unknown, noCredential);
        using (var malformed = await http.PostAsJsonAsync(SessionsPath, new { companyId = 1, branchId = 1, staffId = "e1-staff-1-1" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        }

        for (var attempt = 1; attempt < 5; attempt++)
        {
            Assert.Equal(unknown, await FailureTitleAsync(http, SignIn(1, 1, "e1-staff-1-1", password + "x")));
        }
        Assert.Equal(4, await ScalarAsync<int>(database, "SELECT failed_attempts FROM repairtwin_e1.staff_credentials WHERE staff_id = 'e1-staff-1-1'"));
        Assert.Equal(unknown, await FailureTitleAsync(http, SignIn(1, 1, "e1-staff-1-1", password + "x")));
        Assert.True(await ScalarAsync<bool>(database,
            "SELECT locked_until > now() + interval '14 minutes' FROM repairtwin_e1.staff_credentials WHERE staff_id = 'e1-staff-1-1'"));
        Assert.Equal(unknown, await FailureTitleAsync(http, SignIn(1, 1, "e1-staff-1-1", password)));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString,
            "UPDATE repairtwin_e1.staff_credentials SET locked_until = now() - interval '1 second' WHERE staff_id = 'e1-staff-1-1'");
        using var unlocked = await http.PostAsJsonAsync(SessionsPath, SignIn(1, 1, "e1-staff-1-1", password));
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        Assert.Equal(0, await ScalarAsync<int>(database, "SELECT failed_attempts FROM repairtwin_e1.staff_credentials WHERE staff_id = 'e1-staff-1-1'"));
    }

    [PostgreSqlFact]
    public async Task ExpiryPasswordChangeAndInactiveMembershipEndASession()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        using var http = new HttpClient { BaseAddress = origin };
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);

        using var expiring = new CentralIntakeClient(origin, 1, 1, await SignInAsync(http, password));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.staff_sessions SET created_at = now() - interval '9 hours', expires_at = now() - interval '1 hour';
            """);
        await AssertStatusAsync(HttpStatusCode.Unauthorized, () => expiring.ReadQueueAsync());

        using var beforeChange = new CentralIntakeClient(origin, 1, 1, await SignInAsync(http, password));
        Assert.Empty((await beforeChange.ReadQueueAsync()).Items);
        var replacement = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", replacement);
        await AssertStatusAsync(HttpStatusCode.Unauthorized, () => beforeChange.ReadQueueAsync());
        using (var oldPassword = await http.PostAsJsonAsync(SessionsPath, SignIn(1, 1, "e1-staff-1-1", password)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        }

        using var member = new CentralIntakeClient(origin, 1, 1, await SignInAsync(http, replacement));
        Assert.Empty((await member.ReadQueueAsync()).Items);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.staff_memberships SET active = false WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e1-staff-1-1';
            """);
        await AssertStatusAsync(HttpStatusCode.Unauthorized, () => member.ReadQueueAsync());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "olmayan-personel", NewPassword()));
    }

    [PostgreSqlFact]
    public async Task EverySignInAttemptAndSignOutIsAuditedWithoutSecrets()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);

        await FailureTitleAsync(http, SignIn(1, 1, "olmayan-personel", password));
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await FailureTitleAsync(http, SignIn(1, 1, "e1-staff-1-1", password + "x"));
        }

        await FailureTitleAsync(http, SignIn(1, 1, "e1-staff-1-1", password));
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString,
            "UPDATE repairtwin_e1.staff_credentials SET locked_until = now() - interval '1 second' WHERE staff_id = 'e1-staff-1-1'");
        var token = await SignInAsync(http, password);
        using (var signOut = new HttpRequestMessage(HttpMethod.Delete, SessionsPath + "/current"))
        {
            signOut.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.NoContent, (await http.SendAsync(signOut)).StatusCode);
        }

        // Aynı anahtarla ikinci çıkış oturum kapatmadığı için yeni kayıt üretmez.
        using (var again = new HttpRequestMessage(HttpMethod.Delete, SessionsPath + "/current"))
        {
            again.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(again)).StatusCode);
        }

        Assert.Equal(
            "olmayan-personel:sign_in_rejected|e1-staff-1-1:sign_in_rejected|e1-staff-1-1:sign_in_rejected|" +
            "e1-staff-1-1:sign_in_rejected|e1-staff-1-1:sign_in_rejected|e1-staff-1-1:account_locked|" +
            "e1-staff-1-1:sign_in_rejected|e1-staff-1-1:sign_in_succeeded|e1-staff-1-1:signed_out",
            await ScalarAsync<string>(database, """
                SELECT string_agg(staff_id || ':' || event_kind, '|' ORDER BY event_id) FROM repairtwin_e1.staff_auth_events
                """));
        Assert.Equal(0L, await ScalarAsync<long>(database, """
            SELECT count(*) FROM repairtwin_e1.staff_auth_events
            WHERE company_id <> 1 OR branch_id <> 1 OR client_address IS DISTINCT FROM inet '127.0.0.1'
            """));
        var dump = await ScalarAsync<string>(database,
            "SELECT string_agg(e::text, '|') FROM repairtwin_e1.staff_auth_events e");
        Assert.DoesNotContain(password, dump, StringComparison.Ordinal);
        Assert.DoesNotContain(token, dump, StringComparison.OrdinalIgnoreCase);
    }

    [PostgreSqlFact]
    public async Task SignInAttemptsFromOneAddressAreRateLimited()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        using var http = new HttpClient { BaseAddress = origin };
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);
        var token = await SignInAsync(http, password);

        // Farklı hesaplara yayılan denemeler hesap kilidine takılmaz; adres sınırı bunları durdurur.
        for (var attempt = 2; attempt <= SignInPermitsPerMinute; attempt++)
        {
            await FailureTitleAsync(http, SignIn(1, 1, $"deneme-{attempt}", password));
        }

        using var limited = await http.PostAsJsonAsync(SessionsPath, SignIn(1, 1, "e1-staff-1-1", password));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal((long)SignInPermitsPerMinute, await ScalarAsync<long>(database,
            "SELECT count(*) FROM repairtwin_e1.staff_auth_events WHERE event_kind IN ('sign_in_succeeded', 'sign_in_rejected')"));

        // Sınır yalnızca girişe uygulanır; açık oturum çalışmaya devam eder.
        using var desk = new CentralIntakeClient(origin, 1, 1, token);
        Assert.Empty((await desk.ReadQueueAsync()).Items);
    }

    private static async Task<string> SignInAsync(HttpClient http, string password)
    {
        using var response = await http.PostAsJsonAsync(SessionsPath, SignIn(1, 1, "e1-staff-1-1", password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SessionBody>())!.Token;
    }

    private static async Task<string?> FailureTitleAsync(HttpClient http, object body)
    {
        using var response = await http.PostAsJsonAsync(SessionsPath, body);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProblemBody>())?.Title;
    }

    private static async Task<T> ScalarAsync<T>(PostgreSqlTestDatabase database, string query)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand(query);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertStatusAsync(HttpStatusCode expected, Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(action);
        Assert.Equal(expected, error.StatusCode);
    }

    private static object SignIn(int companyId, int branchId, string staffId, string password) =>
        new { companyId, branchId, staffId, password };

    // Parolalar her koşuda üretilir; depoda sabit parola tutulmaz.
    private static string NewPassword() => "Sentetik-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

    private sealed record SessionBody(string Token, DateTimeOffset ExpiresAt);

    private sealed record ProblemBody(string? Title);
}
