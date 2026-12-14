using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;

namespace RepairTwin.Desktop;

internal sealed class CentralOperationsForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly int companyId;
    private readonly int branchId;
    private readonly LabelControl open = MetricValue();
    private readonly LabelControl ready = MetricValue();
    private readonly LabelControl delivered = MetricValue();
    private readonly LabelControl pendingQuote = MetricValue();
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Servis durumu sayıları" };
    private readonly GridView statuses = new();
    private readonly SimpleButton refresh = new() { Text = "Yenile", Width = 93, Height = 32 };
    private readonly SimpleButton queue = new() { Text = "İş kuyruğu", Width = 105, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private bool busy;

    public CentralOperationsForm(CentralIntakeClient client, int companyId, int branchId)
    {
        this.client = client;
        this.companyId = companyId;
        this.branchId = branchId;
        Text = "Şube operasyonu";
        ClientSize = new Size(815, 545);
        MinimumSize = new Size(660, 480);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
        for (var index = 0; index < 4; index++)
        {
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        }
        cards.Controls.Add(MetricCard("Açık iş", open), 0, 0);
        cards.Controls.Add(MetricCard("Teslime hazır", ready), 1, 0);
        cards.Controls.Add(MetricCard("Teslim edilen", delivered), 2, 0);
        cards.Controls.Add(MetricCard("Teklif kararı bekleyen", pendingQuote), 3, 0);

        grid.MainView = statuses;
        grid.ViewCollection.Add(statuses);
        statuses.OptionsBehavior.Editable = false;
        statuses.OptionsView.ShowGroupPanel = false;
        statuses.OptionsView.ShowIndicator = false;
        statuses.OptionsCustomization.AllowSort = false;
        statuses.RowHeight = 28;
        statuses.Columns.AddVisible(nameof(StatusRow.Status), "Servis durumu").Width = 360;
        statuses.Columns.AddVisible(nameof(StatusRow.Count), "Kayıt").Width = 110;

        var scope = new LabelControl { Text = $"Şirket {companyId}  ·  Şube {branchId}", Dock = DockStyle.Fill };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        actions.Controls.AddRange([refresh, queue, close]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(cards, 0, 1);
        layout.Controls.Add(grid, 0, 2);
        layout.Controls.Add(message, 0, 3);
        layout.Controls.Add(actions, 0, 4);
        Controls.Add(layout);

        Shown += async (_, _) => await LoadAsync();
        refresh.Click += async (_, _) => await LoadAsync();
        queue.Click += (_, _) => OpenQueue();
        FormClosing += (_, args) => args.Cancel = busy;
        CancelButton = close;
    }

    public string? TrackingNumber { get; private set; }

    private async Task LoadAsync()
    {
        if (busy)
        {
            return;
        }
        busy = true;
        refresh.Enabled = queue.Enabled = close.Enabled = false;
        open.Text = ready.Text = delivered.Text = pendingQuote.Text = "—";
        grid.DataSource = null;
        message.Text = "Şube özeti yükleniyor…";
        try
        {
            ShowSummary(await client.ReadOperationsSummaryAsync());
        }
        catch (HttpRequestException error)
        {
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu şubenin operasyon özetini görme yetkiniz yok.",
                _ => "Operasyon özeti alınamadı. Bağlantıyı kontrol edip yenileyin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Operasyon özeti alınamadı. Biraz sonra yenileyin.";
        }
        finally
        {
            busy = false;
            refresh.Enabled = queue.Enabled = close.Enabled = true;
        }
    }

    private void ShowSummary(CentralOperationsSummary summary)
    {
        open.Text = summary.Open.ToString("N0", Turkish);
        ready.Text = summary.ReadyForDelivery.ToString("N0", Turkish);
        delivered.Text = summary.Delivered.ToString("N0", Turkish);
        pendingQuote.Text = summary.WaitingQuoteApproval.ToString("N0", Turkish);
        grid.DataSource = new[]
        {
            new StatusRow("Alındı", summary.Received),
            new StatusRow("İnceleniyor", summary.UnderInspection),
            new StatusRow("Yeniden onarım", summary.Rework),
            new StatusRow("Kalite kararı bekliyor", summary.WaitingQuality),
            new StatusRow("Kalite başarısız", summary.QualityFailed),
            new StatusRow("Teslime hazır", summary.ReadyForDelivery),
            new StatusRow("Teslim edildi", summary.Delivered),
            new StatusRow("İptal", summary.Cancelled),
            new StatusRow("Onarılamadı", summary.Unrepairable)
        };
        var observed = summary.ObservedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Turkish);
        message.Text = $"{summary.Total.ToString("N0", Turkish)} servis kaydı  ·  Son güncelleme {observed}";
    }

    private void OpenQueue()
    {
        using var dialog = new CentralQueueForm(client, companyId, branchId, assignedOnly: false);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.TrackingNumber is { } trackingNumber)
        {
            TrackingNumber = trackingNumber;
            DialogResult = DialogResult.OK;
        }
    }

    private static LabelControl MetricValue() => new()
    {
        Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None,
        Appearance = { FontSizeDelta = 13, FontStyleDelta = FontStyle.Bold }
    };

    private static Control MetricCard(string title, LabelControl value)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(11, 7, 7, 6), BackColor = Color.FromArgb(235, 241, 247)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new LabelControl { Text = title, Dock = DockStyle.Fill }, 0, 0);
        value.AccessibleName = title;
        layout.Controls.Add(value, 0, 1);
        return layout;
    }

    private sealed record StatusRow(string Status, long Count);
}
