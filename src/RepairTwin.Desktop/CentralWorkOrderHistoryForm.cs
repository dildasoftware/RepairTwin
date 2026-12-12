using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;

namespace RepairTwin.Desktop;

internal sealed class CentralWorkOrderHistoryForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly string trackingNumber;
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "İş emri atama geçmişi" };
    private readonly GridView records = new();
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton refresh = new() { Text = "En yeni", Width = 90, Height = 32 };
    private readonly SimpleButton older = new() { Text = "Daha eski", Width = 95, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private int? beforeRevision;
    private bool busy;

    public CentralWorkOrderHistoryForm(CentralIntakeClient client, string trackingNumber, int companyId, int branchId)
    {
        this.client = client;
        this.trackingNumber = trackingNumber;
        Text = $"{trackingNumber} · Atama geçmişi";
        ClientSize = new Size(830, 480);
        MinimumSize = new Size(700, 390);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        grid.MainView = records;
        grid.ViewCollection.Add(records);
        records.OptionsBehavior.Editable = false;
        records.OptionsView.ShowGroupPanel = false;
        records.OptionsView.ShowIndicator = false;
        records.OptionsCustomization.AllowSort = false;
        records.RowHeight = 32;
        records.Columns.AddVisible(nameof(HistoryRow.Revision), "Sürüm").Width = 64;
        records.Columns.AddVisible(nameof(HistoryRow.Technician), "Teknisyen").Width = 158;
        records.Columns.AddVisible(nameof(HistoryRow.Priority), "Öncelik").Width = 102;
        records.Columns.AddVisible(nameof(HistoryRow.Staff), "Kaydeden personel").Width = 175;
        records.Columns.AddVisible(nameof(HistoryRow.Time), "Tarih ve saat").Width = 168;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var scope = new LabelControl { Text = $"Şirket {companyId}  ·  Şube {branchId}", Dock = DockStyle.Fill };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        buttons.Controls.AddRange([refresh, older, close]);
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        layout.Controls.Add(message, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        Controls.Add(layout);

        Shown += async (_, _) => await LoadAsync(null);
        refresh.Click += async (_, _) => await LoadAsync(null);
        older.Click += async (_, _) => await LoadAsync(beforeRevision);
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
        grid.DataSource = null;
        beforeRevision = null;
        message.Text = "Atama geçmişi yükleniyor…";
        UpdateActions();
        try
        {
            var page = await client.ReadWorkOrderHistoryAsync(trackingNumber, cursor);
            beforeRevision = page.BeforeRevision;
            grid.DataSource = page.Entries.Select(item => new HistoryRow(item.Revision, item.TechnicianName,
                CentralWorkOrderForm.PriorityText(item.Priority), item.StaffId,
                item.OccurredAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Turkish))).ToList();
            message.Text = page.Entries.Count == 0 ? "Bu sayfada atama olayı yok." : $"{page.Entries.Count} atama olayı";
        }
        catch (HttpRequestException error)
        {
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu şubede iş emri geçmişini görme yetkiniz yok.",
                HttpStatusCode.NotFound => "Kayıt bulunamadı.",
                _ => "Atama geçmişi alınamadı. Bağlantıyı kontrol edip yenileyin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Atama geçmişi alınamadı. Biraz sonra yenileyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        refresh.Enabled = close.Enabled = !busy;
        older.Enabled = !busy && beforeRevision.HasValue;
    }

    private sealed record HistoryRow(int Revision, string Technician, string Priority, string Staff, string Time);
}
