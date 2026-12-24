using DevExpress.XtraEditors;
using RepairTwin.ApiClient;

namespace RepairTwin.Desktop;

/// <summary>Seçili kayıt için müşteri takip bağlantısı açma, kopyalama ve iptal etme penceresi.</summary>
internal sealed class CentralTrackingLinkForm : XtraForm
{
    private readonly CentralIntakeClient client;
    private readonly string trackingNumber;
    private readonly TextEdit address = new() { Dock = DockStyle.Fill, AccessibleName = "Müşteri takip bağlantısı" };
    private readonly LabelControl status = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton create = new() { Text = "Bağlantı oluştur", Width = 130, Height = 32 };
    private readonly SimpleButton copy = new() { Text = "Kopyala", Width = 90, Height = 32, Enabled = false };
    private readonly SimpleButton revoke = new() { Text = "Tüm bağlantıları iptal et", Width = 180, Height = 32 };

    public CentralTrackingLinkForm(CentralIntakeClient client, string trackingNumber)
    {
        this.client = client;
        this.trackingNumber = trackingNumber;
        Text = $"{trackingNumber} · Müşteri takip bağlantısı";
        ClientSize = new Size(640, 220);
        MinimumSize = new Size(560, 220);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        address.Properties.ReadOnly = true;
        status.Text = "Müşteri bu bağlantıda durumu, tarihleri ve karar bekleyen güncel teklifi görür; teklifi buradan onaylayabilir veya reddedebilir. Bağlantı 30 gün geçerlidir ve yalnız oluşturulduğu anda gösterilir.";
        status.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        create.Click += async (_, _) => await RunAsync(CreateAsync);
        revoke.Click += async (_, _) => await RunAsync(RevokeAsync);
        copy.Click += (_, _) => CopyAddress();
        var close = new SimpleButton { Text = "Kapat", Width = 87, Height = 32, DialogResult = DialogResult.Cancel };
        CancelButton = close;

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        actions.Controls.AddRange([create, copy, revoke, close]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(new LabelControl { Text = "Müşteriye verilecek bağlantı", Dock = DockStyle.Fill }, 0, 0);
        layout.Controls.Add(address, 0, 1);
        layout.Controls.Add(status, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);
    }

    private async Task CreateAsync()
    {
        var link = await client.CreateTrackingLinkAsync(trackingNumber);
        address.Text = link.Address.AbsoluteUri;
        copy.Enabled = true;
        CopyAddress();
        status.Text = $"Bağlantı oluşturuldu ve panoya kopyalandı. Son geçerlilik: {link.ExpiresAt.ToLocalTime():dd.MM.yyyy HH:mm}. " +
            "Pencere kapanınca bağlantı tekrar gösterilemez; gerekirse yenisini oluşturun.";
    }

    private async Task RevokeAsync()
    {
        if (XtraMessageBox.Show(this, $"{trackingNumber} için verilen bütün takip bağlantıları iptal edilsin mi? Müşteri eski bağlantıyla kaydı göremez.",
                "Bağlantıları iptal et", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        var revoked = await client.RevokeTrackingLinksAsync(trackingNumber);
        address.Text = string.Empty;
        copy.Enabled = false;
        status.Text = revoked == 0 ? "İptal edilecek geçerli bağlantı yoktu." : $"{revoked} bağlantı iptal edildi.";
    }

    private void CopyAddress()
    {
        if (address.Text.Length > 0)
        {
            Clipboard.SetText(address.Text);
        }
    }

    private async Task RunAsync(Func<Task> operation)
    {
        create.Enabled = revoke.Enabled = false;
        try
        {
            await operation();
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or InvalidDataException)
        {
            status.Text = error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                ? "Bu sunucu takip bağlantısını desteklemiyor ya da kayıt bulunamadı (yalnız PostgreSQL merkezî profilinde çalışır)."
                : "İşlem tamamlanamadı: " + error.Message;
        }
        finally
        {
            create.Enabled = revoke.Enabled = true;
        }
    }
}
