using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>ADR-001 3. dilim: ağdaki API yalnız HTTPS ile açılır; istemci sertifika doğrulamasını atlamaz.</summary>
public sealed class ApiTlsTests
{
    [Theory]
    [InlineData("https://servis.example:8443")]
    [InlineData("https://servis.example")]
    [InlineData("https://servis.example:8443/")]
    public void ClientAcceptsAnHttpsHostNameOrigin(string endpoint)
    {
        using var client = new CentralIntakeClient(new Uri(endpoint), 1, 1, new string('A', 64));
    }

    [Theory]
    [InlineData("http://servis.example:8443")]
    [InlineData("https://192.168.1.20:8443")]
    [InlineData("https://user@servis.example:8443")]
    [InlineData("https://servis.example:8443/api")]
    [InlineData("https://servis.example:8443/?tenant=1")]
    [InlineData("https://servis.example:8443/#fragment")]
    public void ClientRejectsPlainNetworkHttpAndAmbiguousHttpsOrigins(string endpoint)
    {
        Assert.ThrowsAny<ArgumentException>(() => new CentralIntakeClient(new Uri(endpoint), 1, 1, new string('A', 64)));
    }

    [Fact]
    public async Task ApiRefusesANetworkListenerWithoutCertificate()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceIntakeDemo.CreateAsync(listener: new ApiListenerOptions(IPAddress.Any, 0, null)));
    }

    [Fact]
    public void ListenerSettingsAreReadOnlyFromTheEnvironmentAndValidated()
    {
        Assert.Null(ApiListenerOptions.FromEnvironment(_ => null));
        Assert.Throws<InvalidOperationException>(() => ApiListenerOptions.FromEnvironment(Settings(("REPAIRTWIN_API_LISTEN", "0.0.0.0:8443"))));
        Assert.Throws<InvalidOperationException>(() => ApiListenerOptions.FromEnvironment(Settings(("REPAIRTWIN_API_LISTEN", "servis:8443"))));
        Assert.Throws<InvalidOperationException>(() => ApiListenerOptions.FromEnvironment(Settings(("REPAIRTWIN_API_LISTEN", "127.0.0.1:0"))));
        var loopback = ApiListenerOptions.FromEnvironment(Settings(("REPAIRTWIN_API_LISTEN", "127.0.0.1:5080")));
        Assert.NotNull(loopback);
        Assert.Equal(5080, loopback.Port);
        Assert.Null(loopback.Certificate);
    }

    [Fact]
    public async Task ApiServesOnlyTlsWithTheConfiguredCertificateAndTheClientDoesNotBypassTrust()
    {
        using var certificate = SelfSignedLocalhost();
        var (app, _) = await ServiceIntakeDemo.CreateAsync(listener: new ApiListenerOptions(IPAddress.Loopback, 0, certificate));
        await using var server = app;
        await server.StartAsync();
        var address = new Uri(Assert.Single(server.Urls));
        Assert.Equal(Uri.UriSchemeHttps, address.Scheme);

        // Sertifikayı açıkça tanıyan istemci TLS el sıkışmasını tamamlar ve API yanıt verir
        // (SQLite profilinde giriş ucu olmadığı için yanıt 404'tür; önemli olan HTTP yanıtının TLS üzerinden gelmesidir).
        using var pinned = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            SslOptions = { RemoteCertificateValidationCallback = (_, presented, _, _) =>
                presented is not null && presented.GetCertHashString() == certificate.GetCertHashString() }
        });
        using var response = await pinned.GetAsync(new Uri($"https://localhost:{address.Port}/api/auth/sessions"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(new Version(1, 1), response.Version);

        // Aynı porta düz HTTP ile konuşulamaz.
        using var plain = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
        await Assert.ThrowsAnyAsync<Exception>(() => plain.GetAsync(new Uri($"http://127.0.0.1:{address.Port}/api/auth/sessions")));

        // Uygulama istemcisi güvenilmeyen (kendinden imzalı) sertifikayı reddeder; parola gönderilmeden bağlantı kesilir.
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => CentralIntakeClient.SignInAsync(
            new Uri($"https://localhost:{address.Port}"), 1, 1, "e1-staff-1-1", Convert.ToHexString(RandomNumberGenerator.GetBytes(16))));
        Assert.IsAssignableFrom<System.Security.Authentication.AuthenticationException>(error.InnerException);
    }

    private static Func<string, string?> Settings(params (string Name, string Value)[] values) =>
        name => values.FirstOrDefault(value => value.Name == name).Value;

    private static X509Certificate2 SelfSignedLocalhost()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
        // Windows'ta geçici anahtarlar TLS'de kullanılamadığı için PFX olarak yeniden yüklenir.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), password: null);
    }
}
