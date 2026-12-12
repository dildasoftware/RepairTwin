using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralQueueForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly bool assignedOnly;
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Şube servis kuyruğu" };
    private readonly GridView rows = new();
    private readonly SimpleButton open = new() { Text = "Kaydı aç", Width = 105, Height = 32 };
    private readonly SimpleButton refresh = new() { Text = "Yenile", Width = 84, Height = 32 };
    private readonly SimpleButton previous = new() { Text = "Önceki", Width = 84, Height = 32 };
    private readonly SimpleButton next = new() { Text = "Sonraki", Width = 84, Height = 32 };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly List<IntakeQueueCursor?> pageStarts = [null];
    private int pageIndex;
    private IntakeQueueCursor? nextPage;
    private bool busy;

    public string? TrackingNumber { get; private set; }

    public CentralQueueForm(CentralIntakeClient client, int companyId, int branchId, bool assignedOnly)
    {
        this.client = client;
        this.assignedOnly = assignedOnly;
        Text = assignedOnly ? "Bana atanan işler" : "Merkezî servis kuyruğu";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(660, 420);
        ClientSize = new Size(850, 505);
        ShowInTaskbar = false;
        MinimizeBox = false;

        grid.MainView = rows;
        grid.ViewCollection.Add(rows);
        rows.OptionsBehavior.Editable = false;
        rows.OptionsView.ShowGroupPanel = false;
        rows.OptionsView.ShowIndicator = false;
        rows.OptionsSelection.EnableAppearanceFocusedCell = false;
        rows.OptionsCustomization.AllowSort = false;
        rows.RowHeight = 32;
        rows.Columns.AddVisible(nameof(QueueRow.TrackingNumber), "Takip numarası").Width = 142;
        rows.Columns.AddVisible(nameof(QueueRow.DeviceId), "Cihaz numarası").Width = 125;
        rows.Columns.AddVisible(nameof(QueueRow.ReceivedAt), "Kabul zamanı").Width = 172;
        rows.Columns.AddVisible(nameof(QueueRow.Status), "Durum").Width = 140;
        if (assignedOnly)
        {
            rows.Columns.AddVisible(nameof(QueueRow.Priority), "Öncelik").Width = 96;
        }
        rows.FocusedRowChanged += (_, _) => UpdateActions();
        rows.DoubleClick += (_, _) => OpenSelected();
        open.Click += (_, _) => OpenSelected();
        refresh.Click += async (_, _) => await LoadPageAsync(0, null);
        previous.Click += async (_, _) => await LoadPageAsync(pageIndex - 1, pageStarts[pageIndex - 1]);
        next.Click += async (_, _) => await LoadPageAsync(pageIndex + 1, nextPage);
        AcceptButton = open;
        Shown += async (_, _) => await LoadPageAsync(0, null);
        FormClosing += (_, args) => args.Cancel = busy;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var scope = new LabelControl { Dock = DockStyle.Fill, Text = $"Şirket {companyId}  ·  Şube {branchId}" };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        actions.Controls.AddRange([open, refresh, previous, next]);
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        layout.Controls.Add(message, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);
        UpdateActions();
    }

    private async Task LoadPageAsync(int targetIndex, IntakeQueueCursor? cursor)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        grid.DataSource = null;
        nextPage = null;
        message.Text = "İş kuyruğu yükleniyor…";
        UpdateActions();
        try
        {
            var page = assignedOnly ? await client.ReadAssignedQueueAsync(cursor) : await client.ReadQueueAsync(cursor);
            pageIndex = targetIndex;
            pageStarts.RemoveRange(targetIndex, pageStarts.Count - targetIndex);
            pageStarts.Add(cursor);
            nextPage = page.Next;
            grid.DataSource = page.Items.Select(item => new QueueRow(item.TrackingNumber, item.DeviceId,
                item.ReceivedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish),
                CentralIntakeForm.StatusLabel(item.Status),
                item.Priority is { } priority ? CentralWorkOrderForm.PriorityText(priority) : "")).ToList();
            message.Text = page.Items.Count == 0 ? "Bu sayfada kayıt yok." : $"Sayfa {pageIndex + 1}  ·  {page.Items.Count} kayıt";
        }
        catch (HttpRequestException error)
        {
            pageIndex = 0;
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => assignedOnly ? "Atanmış işleri görme yetkiniz yok." : "Bu şubenin iş kuyruğunu görme yetkiniz yok.",
                HttpStatusCode.NotFound => "İş kuyruğu için PostgreSQL pilot API’sini kullanın.",
                _ => "İş kuyruğu alınamadı. Bağlantıyı kontrol edip yenileyin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            pageIndex = 0;
            message.Text = "İş kuyruğu alınamadı. Biraz sonra yenileyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void OpenSelected()
    {
        if (!busy && rows.GetFocusedRow() is QueueRow row)
        {
            TrackingNumber = row.TrackingNumber;
            DialogResult = DialogResult.OK;
        }
    }

    private void UpdateActions()
    {
        refresh.Enabled = !busy;
        previous.Enabled = !busy && pageIndex > 0;
        next.Enabled = !busy && nextPage is not null;
        open.Enabled = !busy && rows.GetFocusedRow() is QueueRow;
    }

    private sealed record QueueRow(string TrackingNumber, int DeviceId, string ReceivedAt, string Status, string Priority);
}
