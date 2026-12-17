using System.Net;
using System.Security.Cryptography;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>ADR-001 2. dilim: masaüstü istemcisinin parolayla giriş ve çıkış sözleşmesi.</summary>
public sealed class CentralStaffSignInClientTests
{
    private static readonly Uri Local = new("http://127.0.0.1:5000");

    [Fact]
    public async Task SignInRejectsInvalidInputBeforeAnyRequest()
    {
        var password = NewPassword();
        await Assert.ThrowsAsync<ArgumentException>(() => CentralIntakeClient.SignInAsync(new Uri("http://example.com:5000"), 1, 1, "e1-staff-1-1", password));
        await Assert.ThrowsAsync<ArgumentException>(() => CentralIntakeClient.SignInAsync(new Uri("http://127.0.0.1:5000/api"), 1, 1, "e1-staff-1-1", password));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CentralIntakeClient.SignInAsync(Local, 0, 1, "e1-staff-1-1", password));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CentralIntakeClient.SignInAsync(Local, 1, 0, "e1-staff-1-1", password));
        await Assert.ThrowsAsync<ArgumentException>(() => CentralIntakeClient.SignInAsync(Local, 1, 1, " ", password));
        await Assert.ThrowsAsync<ArgumentException>(() => CentralIntakeClient.SignInAsync(Local, 1, 1, new string('a', 129), password));
        await Assert.ThrowsAsync<ArgumentException>(() => CentralIntakeClient.SignInAsync(Local, 1, 1, "e1-staff-1-1", ""));
    }

    [Fact]
    public async Task SqliteProfileReportsThatPasswordSignInIsUnavailable()
    {
        var (host, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            CentralIntakeClient.SignInAsync(origin, 1, 1, "e1-staff-1-1", NewPassword()));
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        using var demo = new CentralIntakeClient(origin, 1, 1, logins[0].Token);
        Assert.Null(demo.SessionExpiresAt);
    }

    [PostgreSqlFact]
    public async Task StaffSignsInToOneBranchAndSigningOutEndsTheSession()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var password = NewPassword();
        await ServiceIntakeDemo.SetStaffPasswordAsync(database.ConnectionString, "e1-staff-1-1", password);

        Assert.Null(await CentralIntakeClient.SignInAsync(origin, 1, 1, "e1-staff-1-1", password + "x"));
        Assert.Null(await CentralIntakeClient.SignInAsync(origin, 1, 1, "e1-staff-unknown", password));
        Assert.Null(await CentralIntakeClient.SignInAsync(origin, 1, 2, "e1-staff-1-1", password));

        using var desk = await CentralIntakeClient.SignInAsync(origin, 1, 1, " e1-staff-1-1 ", password);
        Assert.NotNull(desk);
        Assert.InRange(desk.SessionExpiresAt!.Value - DateTimeOffset.UtcNow, TimeSpan.FromHours(7.9), TimeSpan.FromHours(8.1));
        Assert.Empty((await desk.ReadQueueAsync()).Items);

        await desk.SignOutAsync();
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => desk.ReadQueueAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        error = await Assert.ThrowsAsync<HttpRequestException>(() => desk.SignOutAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    private static string NewPassword() => "Sentetik-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
}
