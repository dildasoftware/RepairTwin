using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace RepairTwin.Api;

/// <summary>
/// API'nin dinleyeceği adres ve isteğe bağlı TLS sertifikası (ADR-001, 3. dilim).
/// Geri döngü (loopback) dışındaki her adres yalnızca HTTPS ile açılır; sertifikasız ağ dinleyicisi reddedilir.
/// </summary>
public sealed record ApiListenerOptions(IPAddress Address, int Port, X509Certificate2? Certificate)
{
    public const string ListenVariable = "REPAIRTWIN_API_LISTEN";
    public const string CertificateVariable = "REPAIRTWIN_API_CERT";
    public const string CertificatePasswordVariable = "REPAIRTWIN_API_CERT_PASSWORD";

    /// <summary>Ortam değişkenlerinden okur; hiçbiri yoksa <c>null</c> döner ve varsayılan yerel HTTP dinleyicisi kullanılır.</summary>
    public static ApiListenerOptions? FromEnvironment(Func<string, string?> read)
    {
        var listen = read(ListenVariable);
        var certificatePath = read(CertificateVariable);
        if (string.IsNullOrWhiteSpace(listen) && string.IsNullOrWhiteSpace(certificatePath))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(listen) || !IPEndPoint.TryParse(listen.Trim(), out var endpoint) || endpoint.Port == 0)
        {
            throw new InvalidOperationException($"{ListenVariable} değeri IP:port biçiminde olmalıdır (örnek 0.0.0.0:8443).");
        }

        // Sertifika parolası komut satırından alınmaz; süreç listesine düşmemesi için yalnız ortamdan okunur.
        var certificate = string.IsNullOrWhiteSpace(certificatePath)
            ? null
            : X509CertificateLoader.LoadPkcs12FromFile(certificatePath.Trim(), read(CertificatePasswordVariable));
        return new ApiListenerOptions(endpoint.Address, endpoint.Port, certificate).Validated();
    }

    public ApiListenerOptions Validated()
    {
        ArgumentNullException.ThrowIfNull(Address);
        ArgumentOutOfRangeException.ThrowIfLessThan(Port, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Port, 65535);
        if (Certificate is null)
        {
            if (!IPAddress.IsLoopback(Address))
            {
                throw new InvalidOperationException("Ağa açık dinleme için TLS sertifikası gerekir. Sertifikasız API yalnızca 127.0.0.1 üzerinde çalışır.");
            }
        }
        else if (!Certificate.HasPrivateKey)
        {
            throw new InvalidOperationException("TLS sertifikası özel anahtar içermelidir (PFX).");
        }

        return this;
    }

    internal void Apply(KestrelServerOptions options) => options.Listen(Address, Port, listen =>
    {
        if (Certificate is not null)
        {
            listen.UseHttps(Certificate, https => https.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13);
        }
    });
}
