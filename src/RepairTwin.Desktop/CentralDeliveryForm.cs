using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using RepairTwin.ApiClient;

namespace RepairTwin.Desktop;

internal sealed class CentralDeliveryForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly CentralIntakeRecord record;
    private readonly LabelControl heading = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly CheckEdit confirm = new() { Dock = DockStyle.Fill, Text = "Cihazı müşteriye teslim ettim" };
    private readonly SimpleButton save = new() { Text = "Teslimi kaydet", Width = 122, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 86, Height = 32, DialogResult = DialogResult.Cancel };
    private bool approved;
    private bool busy;

    public CentralDeliveryForm(CentralIntakeClient client, CentralIntakeRecord record)
    {
        this.client = client;
        this.record = record;
        Text = $"{record.TrackingNumber} · Cihaz teslimi";
        ClientSize = new Size(550, 235);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        heading.Appearance.FontStyleDelta = FontStyle.Bold;
        heading.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        message.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([save, close]);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(message, 0, 1);
        layout.Controls.Add(confirm, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);

        Shown += async (_, _) => await RunAsync(ReadQualityAsync);
        confirm.CheckedChanged += (_, _) => UpdateActions();
        save.Click += async (_, _) =>
        {
            if (approved && confirm.Checked)
            {
                await SaveAsync();
            }
        };
        FormClosing += (_, args) => args.Cancel = busy;
        AcceptButton = save;
        CancelButton = close;
        UpdateActions();
    }

    private async Task ReadQualityAsync()
    {
        var check = await client.ReadQualityAsync(record.TrackingNumber);
        approved = check.Result is { Passed: true };
        heading.Text = check.Result is { } result ?
            $"Onarım sürümü {check.RepairVersion} · {(result.Passed ? "Kalite kontrolü başarılı" : "Kalite kontrolü başarısız")}\r\n" +
            $"{result.CheckedBy} · {result.CheckedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish)}" : "Kalite kararı bekleniyor";
        message.Text = approved ? "Cihaz teslim edildiyse onay kutusunu işaretleyip kaydedin." :
            "Teslim kaydı için son onarımın başarılı kalite kontrolü gerekir.";
    }

    private async Task SaveAsync()
    {
        var saved = false;
        await RunAsync(async () =>
        {
            await client.DeliverAsync(record);
            saved = true;
        });
        if (saved)
        {
            DialogResult = DialogResult.OK;
        }
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        message.Text = "Sunucudan yanıt bekleniyor…";
        UpdateActions();
        try
        {
            await operation();
        }
        catch (HttpRequestException error)
        {
            approved = false;
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu teslim işlemi için yetkiniz yok.",
                HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed => "Kayıt veya kalite kararı değişti. Servis kaydını yeniden açın.",
                _ => "Teslim sonucu doğrulanamadı. Servis kaydını yeniden açın."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or
            InvalidOperationException or NotSupportedException)
        {
            approved = false;
            message.Text = "Teslim sonucu doğrulanamadı. Servis kaydını yeniden açın.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        close.Enabled = !busy;
        confirm.Enabled = !busy && approved;
        save.Enabled = confirm.Enabled && confirm.Checked;
    }
}
