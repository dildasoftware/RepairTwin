using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;

namespace RepairTwin.Desktop;

internal sealed class CentralQualityHistoryForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly string trackingNumber;
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Kalite kararları" };
    private readonly GridView records = new();
    private readonly MemoEdit details = new() { Dock = DockStyle.Fill, AccessibleName = "Seçilen kararın bulgusu ve testleri" };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly SimpleButton refresh = new() { Text = "En yeni", Width = 90, Height = 32 };
    private readonly SimpleButton older = new() { Text = "Daha eski", Width = 95, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private int? beforeRepairVersion;
    private bool busy;

    public CentralQualityHistoryForm(CentralIntakeClient client, string trackingNumber)
    {
        this.client = client;
        this.trackingNumber = trackingNumber;
        Text = $"{trackingNumber} · Kalite geçmişi";
        ClientSize = new Size(760, 485);
        MinimumSize = new Size(610, 410);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        details.Properties.ReadOnly = true;

        grid.MainView = records;
        grid.ViewCollection.Add(records);
        records.OptionsBehavior.Editable = false;
        records.OptionsView.ShowGroupPanel = false;
        records.OptionsView.ShowIndicator = false;
        records.OptionsCustomization.AllowSort = false;
        records.RowHeight = 32;
        records.Columns.AddVisible(nameof(HistoryRow.RepairVersion), "Onarım sürümü").Width = 105;
        records.Columns.AddVisible(nameof(HistoryRow.Outcome), "Sonuç").Width = 88;
        records.Columns.AddVisible(nameof(HistoryRow.Inspector), "Kontrol eden").Width = 177;
        records.Columns.AddVisible(nameof(HistoryRow.Time), "Tarih ve saat").Width = 165;
        records.FocusedRowChanged += (_, _) => ShowDetails();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        buttons.Controls.AddRange([refresh, older, close]);
        layout.Controls.Add(grid, 0, 0);
        layout.Controls.Add(new LabelControl { Text = "Bulgu ve test sonuçları", Dock = DockStyle.Fill }, 0, 1);
        layout.Controls.Add(details, 0, 2);
        layout.Controls.Add(message, 0, 3);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);

        Shown += async (_, _) => await LoadAsync(null);
        refresh.Click += async (_, _) => await LoadAsync(null);
        older.Click += async (_, _) => await LoadAsync(beforeRepairVersion);
        FormClosing += (_, args) => args.Cancel = busy;
        CancelButton = close;
        UpdateActions();
    }

    private async Task LoadAsync(int? cursor)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        beforeRepairVersion = null;
        grid.DataSource = null;
        details.Text = "";
        message.Text = "Kalite geçmişi yükleniyor…";
        UpdateActions();
        try
        {
            var page = await client.ReadQualityHistoryAsync(trackingNumber, cursor);
            beforeRepairVersion = page.BeforeRepairVersion;
            grid.DataSource = page.Entries.Select(item => new HistoryRow(item.RepairVersion, item.Result)).ToList();
            ShowDetails();
            message.Text = page.Entries.Count == 0 ? "Kayıtlı kalite kararı yok." : $"{page.Entries.Count} kalite kararı";
        }
        catch (HttpRequestException error)
        {
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu şubede kalite geçmişini görme yetkiniz yok.",
                HttpStatusCode.NotFound => "Servis kaydı bulunamadı.",
                _ => "Kalite geçmişi alınamadı. Bağlantıyı kontrol edin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Kalite geçmişi alınamadı. Biraz sonra yenileyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void ShowDetails()
    {
        if (records.GetFocusedRow() is not HistoryRow row)
        {
            details.Text = "";
            return;
        }

        var lines = row.Result.Items.Select(item => $"{item.Label} · {OutcomeText(item.Passed)}");
        var findings = row.Result.Note ?? "Bulgu kaydedilmedi.";
        details.Text = $"{findings}{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine, lines)}";
    }

    private void UpdateActions()
    {
        refresh.Enabled = close.Enabled = !busy;
        older.Enabled = !busy && beforeRepairVersion.HasValue;
    }

    private static string OutcomeText(bool passed) => passed ? "Başarılı" : "Başarısız";

    private sealed record HistoryRow(int RepairVersion, CentralQualityResult Result)
    {
        public string Outcome => OutcomeText(Result.Passed);
        public string Inspector => Result.CheckedBy;
        public string Time => Result.CheckedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Turkish);
    }
}
