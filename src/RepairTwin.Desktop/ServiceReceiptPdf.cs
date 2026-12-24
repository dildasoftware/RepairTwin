using System.Globalization;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal static class ServiceReceiptPdf
{
    private const string Unrecorded = "Kaydedilmemiş";
    private static readonly Color Accent = Color.FromArgb(29, 61, 82);
    private static readonly Color TextColor = Color.FromArgb(30, 41, 59);
    private static readonly Color Secondary = Color.FromArgb(71, 85, 105);

    public static void Export(ServiceReceipt receipt, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("PDF hedefi yazılabilir olmalıdır.", nameof(destination));
        }

        using var printing = new PrintingSystem();
        using var link = new Link(printing)
        {
            PaperKind = DXPaperKind.A4,
            Margins = new DXMargins(60, 60, 60, 60),
            VerticalContentSplitting = VerticalContentSplitting.Smart
        };

        var small = new DXFont("Segoe UI", 9);
        link.CreateMarginalHeaderArea += (_, args) =>
        {
            var graph = args.Graph;
            Prepare(graph);
            graph.Font = small;
            graph.DrawString($"RepairTwin AI  |  {receipt.TrackingNumber}", Secondary,
                new RectangleF(0, 13, graph.ClientPageSize.Width, Math.Max(24, LineHeight(graph, small))), BorderSide.None);
        };
        link.CreateMarginalFooterArea += (_, args) =>
        {
            var graph = args.Graph;
            Prepare(graph);
            graph.Font = small;
            graph.DrawPageInfo(PageInfo.NumberOfTotal, "Sayfa {0}/{1}", Secondary,
                new RectangleF(0, 9, graph.ClientPageSize.Width, Math.Max(24, LineHeight(graph, small))), BorderSide.None);
        };
        link.CreateDetailArea += (_, args) => DrawReceipt(args.Graph, receipt);
        link.CreateDocument();
        link.ExportToPdf(destination);
    }

    // Satır yükseklikleri Segoe UI'nin satır aralığından (yaklaşık 1,33 em) küçük olursa ş, ç, g, y gibi harflerin alt kısmı kesilir.
    private static void DrawReceipt(BrickGraphics graph, ServiceReceipt receipt)
    {
        Prepare(graph);
        var title = new DXFont("Segoe UI", 21, DXFontStyle.Bold);
        var heading = new DXFont("Segoe UI", 12, DXFontStyle.Bold);
        var label = new DXFont("Segoe UI", 10, DXFontStyle.Bold);
        var body = new DXFont("Segoe UI", 10);
        var width = graph.ClientPageSize.Width;
        var top = 0f;

        DrawLine(receipt.Delivery is null ? "Servis kabul fişi" : "Servis teslim fişi", title, Accent, 40);
        DrawLine($"Takip numarası: {receipt.TrackingNumber}", heading, Accent, 27);
        top += 9;

        Section("Müşteri ve cihaz");
        Field("Müşteri", receipt.CustomerName);
        Field("Cihaz", receipt.DeviceModel);
        Field("Seri numarası", receipt.SerialNumber);

        Section("Kabul bilgileri");
        Field("Kabul zamanı", Timestamp(receipt.ReceivedAt));
        Field("Arıza açıklaması", receipt.FaultDescription);
        Field("Fiziksel durum", receipt.Condition?.Appearance switch
        {
            DeviceAppearance.NotInspected => "İncelenmedi",
            DeviceAppearance.NoVisibleDamage => "Görünür hasar yok",
            DeviceAppearance.VisibleWear => "Kullanım izleri var",
            DeviceAppearance.VisibleDamage => "Görünür hasar var",
            _ => Unrecorded
        });
        Field("Teslim alınan aksesuarlar", receipt.Condition?.Accessories);
        Field("Hasar / kabul notu", receipt.Condition?.Note);

        if (receipt.Delivery is { } delivery)
        {
            Section("Teslim bilgileri");
            Field("Teslim zamanı", Timestamp(delivery.DeliveredAt));
            Field("Onarım notu", delivery.RepairNote);
            Field("Son kalite kontrolü", delivery.Quality is { } quality
                ? $"{(quality.Passed ? "Geçti" : "Kaldı")} · {Timestamp(quality.CheckedAt)}"
                : "Kalite kontrol kaydı yok");
            if (delivery.Quality is { } check)
            {
                Field("Kontrol notu", check.Note);
            }

            Field("Garanti bitişi", delivery.WarrantyEndsOn?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                ?? "Garanti kaydı yok");
        }

        void Section(string caption)
        {
            top += 7;
            DrawLine(caption, heading, Accent, 25);
            top += 2;
        }

        void Field(string caption, string? value)
        {
            graph.Font = body;
            using var lines = WrapLines(string.IsNullOrWhiteSpace(value) ? Unrecorded : value, graph, width - 8).GetEnumerator();
            graph.BeginUnionRect();
            DrawLine(caption, label, Secondary, 20);
            graph.Font = body;
            if (lines.MoveNext())
            {
                DrawLine(lines.Current, body, TextColor, 20);
            }
            graph.EndUnionRect();
            while (lines.MoveNext())
            {
                DrawLine(lines.Current, body, TextColor, 20);
            }

            top += 5;
        }

        void DrawLine(string text, DXFont font, Color color, float height)
        {
            graph.Font = font;
            height = Math.Max(height, LineHeight(graph, font));
            graph.DrawString(text, color, new RectangleF(0, top, width, height), BorderSide.None);
            top += height;
        }
    }

    /// <summary>
    /// Satır yüksekliği yazı tipinin gerçek ölçüsünden alınır; Windows ekran ölçeği (%125, %150) yazıyı büyüttüğünde
    /// sabit yükseklik g, ş, ç, y gibi harflerin altını keserdi. Ölçü, çizimle aynı grafik ortamında yapılır.
    /// </summary>
    private static float LineHeight(BrickGraphics graph, DXFont font) =>
        MathF.Ceiling(graph.MeasureString("ÇĞİŞÜ gğyşçp", font).Height) + 1;

    private static void Prepare(BrickGraphics graph)
    {
        graph.PageUnit = DXGraphicsUnit.Pixel;
        graph.StringFormat = new BrickStringFormat(DXStringFormatFlags.NoWrap, DXStringAlignment.Near, DXStringAlignment.Center);
    }

    private static IEnumerable<string> WrapLines(string text, BrickGraphics graph, float width)
    {
        foreach (var paragraph in text.ReplaceLineEndings("\n").Replace("\t", "    ").Split('\n'))
        {
            if (paragraph.Length == 0)
            {
                yield return "";
                continue;
            }

            var elements = StringInfo.ParseCombiningCharacters(paragraph);
            for (var first = 0; first < elements.Length;)
            {
                var next = first;
                var previousSpace = -1;
                while (next < elements.Length)
                {
                    var end = next + 1 == elements.Length ? paragraph.Length : elements[next + 1];
                    if (next > first && graph.MeasureString(paragraph[elements[first]..end]).Width > width)
                    {
                        if (previousSpace > first)
                        {
                            next = previousSpace;
                        }
                        break;
                    }

                    if (char.IsWhiteSpace(paragraph[elements[next]]))
                    {
                        previousSpace = next + 1;
                    }
                    next++;
                }

                var endOfLine = next == elements.Length ? paragraph.Length : elements[next];
                yield return paragraph[elements[first]..endOfLine].TrimEnd();
                first = next;
                while (first < elements.Length && char.IsWhiteSpace(paragraph[elements[first]]))
                {
                    first++;
                }
            }
        }
    }

    private static string Timestamp(DateTimeOffset value) => TurkeyTime.Format(value);
}
