using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using RepairTwin.Core;

namespace RepairTwin.Api;

/// <summary>
/// Müşterinin takip bağlantısında gördüğü sade Türkçe sayfa. Betik, dış kaynak ve form içermez; yalnız takip numarası,
/// durum ve tarihleri gösterir. Bütün değerler HTML kodlamasıyla yazılır.
/// </summary>
internal static class TrackingPage
{
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private const string Style =
        "body{font-family:system-ui,'Segoe UI',sans-serif;margin:0;background:#f4f6f8;color:#1d2733}" +
        "main{max-width:560px;margin:32px auto;padding:24px;background:#fff;border-radius:10px;border:1px solid #dde3ea}" +
        "h1{font-size:20px;margin:0 0 4px}p{margin:4px 0;color:#4b5866}.durum{font-size:24px;font-weight:600;color:#0f5f9c;margin:16px 0}" +
        "ol{padding-left:20px}li{margin:6px 0}small{display:block;margin-top:20px;color:#6b7785}";

    public static readonly string ContentSecurityPolicy =
        $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; " +
        "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public static string Render(DemoIntakeDetails details)
    {
        var body = new StringBuilder();
        body.Append("<h1>Servis kaydı ").Append(Encode(details.TrackingNumber)).Append("</h1>");
        body.Append("<p>Kabul tarihi: ").Append(Encode(Format(details.ReceivedAt))).Append("</p>");
        body.Append("<div class=\"durum\">").Append(Encode(StatusLabel(details.Status))).Append("</div>");
        body.Append("<h2>Durum geçmişi</h2><ol>");
        foreach (var step in details.History)
        {
            body.Append("<li>").Append(Encode(StatusLabel(step.Status))).Append(" · ").Append(Encode(Format(step.ChangedAt))).Append("</li>");
        }

        body.Append("</ol><small>Saatler Türkiye saatiyle gösterilir. Ayrıntı için servisinizle görüşün.</small>");
        return Page("Servis kaydı " + details.TrackingNumber, body.ToString());
    }

    public static string NotFound() => Page("Takip bağlantısı",
        "<h1>Bağlantı geçersiz</h1><p>Bu takip bağlantısı geçersiz, süresi dolmuş veya iptal edilmiş olabilir. " +
        "Güncel bağlantı için servisinizle görüşün.</p>");

    internal static string StatusLabel(ServiceStatus status) => status switch
    {
        ServiceStatus.Received => "Cihazınız teslim alındı",
        ServiceStatus.UnderInspection => "İnceleniyor",
        ServiceStatus.Repaired => "Onarıldı, teslime hazır",
        ServiceStatus.Delivered => "Teslim edildi",
        ServiceStatus.Rework => "Yeniden onarımda",
        ServiceStatus.Cancelled => "İptal edildi",
        ServiceStatus.Unrepairable => "Onarılamadı",
        _ => "Bilinmeyen durum"
    };

    private static string Format(DateTimeOffset value) => value.ToOffset(TurkeyOffset).ToString("d MMMM yyyy HH:mm", Turkish);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string Page(string title, string body) =>
        "<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        "<meta name=\"robots\" content=\"noindex,nofollow\"><title>" + Encode(title) + "</title><style>" + Style + "</style></head><body><main>" +
        body + "</main></body></html>";
}
