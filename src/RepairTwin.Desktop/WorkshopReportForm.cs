using System.Globalization;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed class WorkshopReportForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private readonly DateEdit from = new() { Width = 118, AccessibleName = "Rapor başlangıç günü" };
    private readonly DateEdit through = new() { Width = 118, AccessibleName = "Rapor bitiş günü" };
    private readonly SimpleButton refresh = new() { Text = "Raporu göster", Width = 116, Height = 32 };
    private readonly LabelControl snapshot = new() { Dock = DockStyle.Fill };
    private readonly LabelControl period = new() { Dock = DockStyle.Fill };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly GridControl groups = new() { Dock = DockStyle.Fill, AccessibleName = "Model ve arıza kategorisi" };
    private readonly GridView groupsView = new();
    private readonly GridControl sources = new() { Dock = DockStyle.Fill, AccessibleName = "Raporun dayandığı servis kayıtları" };
    private readonly GridView sourcesView = new();
    private bool busy;

    public WorkshopReportForm(DbContextOptions<RepairTwinDbContext> options)
    {
        this.options = options;
        Text = "Atölye raporları";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(800, 585);
        ClientSize = new Size(990, 690);
        MinimizeBox = false;
        ShowInTaskbar = false;
        from.DateTime = DateTime.Today.AddDays(-29);
        through.DateTime = DateTime.Today;
        BuildLayout();
        Shown += async (_, _) => await RefreshAsync();
        refresh.Click += async (_, _) => await RefreshAsync();
        groupsView.FocusedRowChanged += (_, _) => ShowSources();
        FormClosing += (_, args) => args.Cancel = busy;
    }

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 10), ColumnCount = 1, RowCount = 9,
            BackColor = Color.FromArgb(245, 248, 250)
        };
        foreach (var row in new[] { 42, 45, 27, 29, 25, -46, 25, -54, 30 })
        {
            layout.RowStyles.Add(row < 0 ? new RowStyle(SizeType.Percent, -row) : new RowStyle(SizeType.Absolute, row));
        }
        var title = new LabelControl { Text = Text, Dock = DockStyle.Fill };
        title.Appearance.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        layout.Controls.Add(title, 0, 0);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        toolbar.Controls.AddRange([new LabelControl { Text = "Başlangıç", Margin = new Padding(0, 8, 6, 0) }, from,
            new LabelControl { Text = "Bitiş", Margin = new Padding(14, 8, 6, 0) }, through, refresh]);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(snapshot, 0, 2);
        layout.Controls.Add(period, 0, 3);
        layout.Controls.Add(new LabelControl { Text = "Model ve arıza kategorisi" }, 0, 4);
        BindGrid(groups, groupsView);
        groupsView.Columns.AddVisible(nameof(GroupRow.Model), "Cihaz modeli").Width = 260;
        groupsView.Columns.AddVisible(nameof(GroupRow.Category), "Kategori").Width = 200;
        groupsView.Columns.AddVisible(nameof(GroupRow.Count), "Kabul adedi").Width = 96;
        groupsView.Columns.AddVisible(nameof(GroupRow.RepeatCount), "Tekrar adedi").Width = 96;
        layout.Controls.Add(groups, 0, 5);
        layout.Controls.Add(new LabelControl { Text = "Seçili grubun servis kayıtları" }, 0, 6);
        BindGrid(sources, sourcesView);
        sourcesView.Columns.AddVisible(nameof(SourceRow.TrackingNumber), "Takip no").Width = 110;
        sourcesView.Columns.AddVisible(nameof(SourceRow.Received), "Kabul günü").Width = 108;
        sourcesView.Columns.AddVisible(nameof(SourceRow.PreviousTrackingNumber), "Önceki onarım").Width = 118;
        sourcesView.Columns.AddVisible(nameof(SourceRow.Diagnosis), "Teşhis").Width = 380;
        layout.Controls.Add(sources, 0, 7);
        layout.Controls.Add(message, 0, 8);
        Controls.Add(layout);
    }

    private async Task RefreshAsync()
    {
        if (busy)
        {
            return;
        }
        busy = true;
        refresh.Enabled = false;
        message.Text = string.Empty;
        try
        {
            if (from.EditValue is not DateTime start || through.EditValue is not DateTime end)
            {
                throw new ArgumentException("Rapor başlangıç ve bitiş gününü seçin.");
            }
            await using var db = new RepairTwinDbContext(options);
            var report = await new WorkshopReports(db, TimeProvider.System)
                .BuildAsync(DateOnly.FromDateTime(start), DateOnly.FromDateTime(end));
            snapshot.Text = $"Güncel açık iş {report.OpenCount}   ·   Güncel gecikme {report.OverdueCount}";
            var average = report.AverageDeliveryHours is double hours ? $"{hours:N1} saat" : "—";
            period.Text = $"{start:dd.MM.yyyy}–{end:dd.MM.yyyy}   ·   Kabul {report.Cases.Count}   ·   Teslim {report.DeliveredCount}   ·   Ortalama teslim süresi {average}";
            groups.DataSource = report.Cases.GroupBy(item => (item.DeviceModel.ToUpperInvariant(), item.Category))
                .Select(group => new GroupRow(group.First().DeviceModel, CategoryText(group.Key.Category), group.Count(),
                    group.Count(item => item.PreviousTrackingNumber is not null), group.ToList()))
                .OrderByDescending(group => group.RepeatCount).ThenByDescending(group => group.Count).ThenBy(group => group.Model).ToList();
            ShowSources();
        }
        catch (Exception error) when (error is ArgumentException or SqliteException or InvalidOperationException)
        {
            message.ForeColor = Color.DarkRed;
            message.Text = error is ArgumentException ? error.Message : "Rapor hazırlanamadı. Yeniden deneyin.";
        }
        finally
        {
            refresh.Enabled = true;
            busy = false;
        }
    }

    private void ShowSources() => sources.DataSource = (groupsView.GetFocusedRow() as GroupRow)?.Cases.ConvertAll(item =>
        new SourceRow(item.TrackingNumber, item.ReceivedAt.LocalDateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            item.PreviousTrackingNumber ?? "—", item.Diagnosis ?? "—"));

    private static void BindGrid(GridControl grid, GridView view)
    {
        grid.MainView = view;
        grid.ViewCollection.Add(view);
        view.OptionsBehavior.Editable = false;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.RowHeight = 31;
    }

    internal static string CategoryText(FaultCategory? category) => category switch
    {
        FaultCategory.Display => "Görüntü",
        FaultCategory.Power => "Güç ve şarj",
        FaultCategory.Connectivity => "Bağlantı",
        FaultCategory.Mechanical => "Mekanik",
        FaultCategory.Software => "Yazılım",
        FaultCategory.Other => "Diğer",
        _ => "Belirtilmedi"
    };

    private sealed record GroupRow(string Model, string Category, int Count, int RepeatCount, List<ReportCase> Cases);
    private sealed record SourceRow(string TrackingNumber, string Received, string PreviousTrackingNumber, string Diagnosis);
}
