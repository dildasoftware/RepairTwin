using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class CentralIntakeClientTests
{
    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.2:8080")]
    [InlineData("http://[::1]:8080")]
    [InlineData("https://127.0.0.1:8080")]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://user@127.0.0.1:8080")]
    [InlineData("http://127.0.0.1:8080/api")]
    [InlineData("http://127.0.0.1:8080/?tenant=1")]
    [InlineData("http://127.0.0.1:8080/#fragment")]
    public void RejectsAnEndpointOutsideTheLoopbackOriginContract(string endpoint)
    {
        Assert.ThrowsAny<ArgumentException>(() => new CentralIntakeClient(new Uri(endpoint), 1, 1, new string('A', 64)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("invalid\r\nheader")]
    public void RejectsAnInvalidTokenBeforeSendingAnyRequest(string token)
    {
        Assert.ThrowsAny<ArgumentException>(() => new CentralIntakeClient(new Uri("http://127.0.0.1:8080"), 1, 1, token));
    }

    [Fact]
    public async Task IntakeRequestsDoNotFollowRedirects()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var server = builder.Build();
        var redirected = 0;
        server.MapGet("/api/companies/1/branches/1/service-requests/RT-000001", () => Results.Redirect("/redirected"));
        server.MapGet("/redirected", () => { Interlocked.Increment(ref redirected); return Results.NotFound(); });
        await server.StartAsync();

        using var client = new CentralIntakeClient(new Uri(Assert.Single(server.Urls)), 1, 1, new string('A', 64));
        await AssertStatusAsync(HttpStatusCode.Redirect, () => client.FindAsync("RT-000001"));
        Assert.Equal(0, Volatile.Read(ref redirected));
    }

    [PostgreSqlFact]
    public async Task StaffUseTheCentralContractAndReceiveRoleScopeAndStaleVersionErrors()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var operatorLogin = Login(logins, "e1-staff-1-1");
        var auditorLogin = Login(logins, "e1-auditor-1-1");
        var otherBranchLogin = Login(logins, "e1-staff-1-2");
        const string fault = "Sentetik ekran arızası";
        var trackingNumber = await AcceptAsync(endpoint, operatorLogin, fault);
        var otherTrackingNumber = await AcceptAsync(endpoint, otherBranchLogin, "Sentetik güç arızası");

        using var staff = Client(endpoint, operatorLogin);
        using var colleague = Client(endpoint, auditorLogin);
        using var otherBranch = Client(endpoint, otherBranchLogin);
        using var outsideScope = new CentralIntakeClient(endpoint, operatorLogin.CompanyId, otherBranchLogin.BranchId, operatorLogin.Token);

        var initial = await staff.FindAsync(trackingNumber);
        var colleagueCopy = await colleague.FindAsync(trackingNumber);
        Assert.Equal(trackingNumber, initial.TrackingNumber);
        Assert.Equal(operatorLogin.DeviceId, initial.DeviceId);
        Assert.Equal(fault, initial.FaultDescription);
        Assert.Equal(ServiceStatus.Received, initial.Status);
        Assert.Equal(ServiceStatus.Received, Assert.Single(initial.History).Status);
        Assert.NotNull(initial.VersionTag);
        Assert.False(initial.VersionTag.IsWeak);
        Assert.Equal(initial.VersionTag, colleagueCopy.VersionTag);
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => colleague.StartInspectionAsync(colleagueCopy));
        await AssertStatusAsync(HttpStatusCode.Forbidden, () => outsideScope.FindAsync(otherTrackingNumber));
        await AssertStatusAsync(HttpStatusCode.NotFound, () => otherBranch.FindAsync(trackingNumber));

        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_membership_roles VALUES (1, 1, 'e1-auditor-1-1', 'intake_operator');
            """);
        await colleague.StartInspectionAsync(colleagueCopy);
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, () => staff.StartInspectionAsync(initial));

        var updated = await staff.FindAsync(trackingNumber);
        Assert.Equal(ServiceStatus.UnderInspection, updated.Status);
        Assert.Equal(new[] { ServiceStatus.Received, ServiceStatus.UnderInspection }, updated.History.Select(item => item.Status));
        Assert.NotNull(updated.VersionTag);
        Assert.False(updated.VersionTag.IsWeak);
        Assert.NotEqual(initial.VersionTag, updated.VersionTag);
    }

    [Fact]
    public async Task SqliteLookupHasNoVersionAndTheClientRejectsInspection()
    {
        var (app, logins) = await ServiceIntakeDemo.CreateAsync();
        await using var server = app;
        await server.StartAsync();
        var endpoint = new Uri(Assert.Single(server.Urls));
        var operatorLogin = Login(logins, "e1-staff-1-1");
        var trackingNumber = await AcceptAsync(endpoint, operatorLogin, "Sentetik SQLite kabulü");
        using var staff = Client(endpoint, operatorLogin);
        using var unauthenticated = new CentralIntakeClient(endpoint, operatorLogin.CompanyId, operatorLogin.BranchId, new string('A', 64));

        await AssertStatusAsync(HttpStatusCode.Unauthorized, () => unauthenticated.FindAsync(trackingNumber));
        var initial = await staff.FindAsync(trackingNumber);
        Assert.Equal(ServiceStatus.Received, initial.Status);
        Assert.Null(initial.VersionTag);
        await Assert.ThrowsAsync<InvalidOperationException>(() => staff.StartInspectionAsync(initial));

        var persisted = await staff.FindAsync(trackingNumber);
        Assert.Equal(ServiceStatus.Received, persisted.Status);
        Assert.Equal(ServiceStatus.Received, Assert.Single(persisted.History).Status);
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient Client(Uri endpoint, DemoBranchLogin login) =>
        new(endpoint, login.CompanyId, login.BranchId, login.Token);

    private static async Task AssertStatusAsync(HttpStatusCode expected, Func<Task> operation)
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(operation);
        Assert.Equal(expected, error.StatusCode);
    }

    private static async Task<string> AcceptAsync(Uri endpoint, DemoBranchLogin login, string faultDescription)
    {
        // Seed a real API acceptance. The central client under test handles lookup and inspection.
        using var http = new HttpClient { BaseAddress = endpoint };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var route = $"/api/companies/{login.CompanyId}/branches/{login.BranchId}/service-requests";
        using var response = await http.PostAsJsonAsync(route, new { deviceId = login.DeviceId, faultDescription });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var location = Assert.IsType<Uri>(response.Headers.Location).OriginalString;
        Assert.StartsWith(route + "/RT-", location);
        return location[(route.Length + 1)..];
    }
}
