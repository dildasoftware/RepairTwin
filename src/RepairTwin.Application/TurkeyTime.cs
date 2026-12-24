using System.Globalization;

namespace RepairTwin.Application;

/// <summary>
/// Müşteriye verilen belgelerde saat Türkiye saatiyle (UTC+03:00, 2016'dan beri yaz saati uygulaması yok) yazılır.
/// Bilgisayarın saat dilimi ayarından bağımsızdır.
/// </summary>
public static class TurkeyTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(3);

    public static DateTimeOffset From(DateTimeOffset value) => value.ToOffset(Offset);

    public static string Format(DateTimeOffset value) =>
        From(value).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " (TSİ)";
}
