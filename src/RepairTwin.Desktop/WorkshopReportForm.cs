using System.Globalization;
using System.Text.Json;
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
    private readonly OllamaServiceSummary summaries;
    private readonly DateEdit from = new() { Width = 118, AccessibleName = "Rapor başlangıç günü" };
    private readonly DateEdit through = new() { Width = 118, AccessibleName = "Rapor bitiş günü" };
    private readonly SimpleButton refresh = new() { Text = "Raporu göster", Width = 116, Height = 32 };
    private readonly SimpleButton review = new() { Text = "Tekrarı AI ile incele", Dock = DockStyle.Right, Width = 155 };
    private readonly LabelControl snapshot = new() { Dock = DockStyle.Fill };
    private readonly LabelControl period = new() { Dock = DockStyle.Fill };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly GridControl groups = new() { Dock = DockStyle.Fill, AccessibleName = "Model ve arıza kategorisi" };
    private readonly GridView groupsView = new();
    private readonly GridControl sources = new() { Dock = DockStyle.Fill, AccessibleName = "Raporun dayandığı servis kayıtları" };
    private readonly GridView sourcesView = new();
    private bool busy;
    private CancellationTokenSource? activeReview;

    public WorkshopReportForm(DbContextOptions<RepairTwinDbContext> options, OllamaServiceSummary summaries)
    {
        this.options = options;
        this.summaries = summaries;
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
        sourcesView.FocusedRowChanged += (_, _) => UpdateActions();
        review.Click += async (_, _) => await ReviewAsync();
        FormClosing += (_, args) =>
        {
            args.Cancel = busy && activeReview is null;
            activeReview?.Cancel();
        };
        UpdateActions();
    }

    private SourceRow? SelectedSource => sourcesView.GetFocusedRow() as SourceRow;

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 10), ColumnCount = 1, RowCount = 9,
            BackColor = Color.FromArgb(245, 248, 250)
        };
        foreach (var row in new[] { 42, 45, 27, 29, 25, -46, 34, -54, 30 })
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
        var sourcesHeader = new Panel { Dock = DockStyle.Fill };
        sourcesHeader.Controls.Add(new LabelControl { Text = "Seçili grubun servis kayıtları", Dock = DockStyle.Fill });
        sourcesHeader.Controls.Add(review);
        layout.Controls.Add(sourcesHeader, 0, 6);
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
        UpdateActions();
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
            message.Text = error is ArgumentException ? RepairTwin.Application.UserMessage.From(error) : "Rapor hazırlanamadı. Yeniden deneyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private async Task ReviewAsync()
    {
        if (busy || SelectedSource is not { Case.PreviousId: int previousId } source)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        activeReview = cancellation;
        busy = true;
        UpdateActions();
        message.ForeColor = Color.FromArgb(0, 111, 101);
        message.Text = $"{source.TrackingNumber} ve {source.PreviousTrackingNumber} yerel modelle inceleniyor.";
        try
        {
            await using var db = new RepairTwinDbContext(options);
            var evidence = await new WorkshopReports(db, TimeProvider.System).LoadEvidenceAsync(source.Case.Id, previousId, cancellation.Token);
            var reviewText = await summaries.ReviewRecurrenceAsync(evidence, cancellation.Token);
            if (!IsDisposed)
            {
                message.Text = "İnceleme hazır.";
                MessageBox.Show(this, $"Kaynak kayıtlar {source.TrackingNumber} ve {source.PreviousTrackingNumber}\n\n{reviewText}",
                    "Tekrar eden arıza · AI incelemesi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or SqliteException)
        {
            if (!IsDisposed)
            {
                message.ForeColor = Color.DarkRed;
                message.Text = "İnceleme alınamadı. Raporu yenileyin ve Ollama’nın çalıştığını kontrol edin.";
            }
        }
        finally
        {
            activeReview = null;
            busy = false;
            if (!IsDisposed)
            {
                UpdateActions();
            }
        }
    }

    private void ShowSources()
    {
        sources.DataSource = (groupsView.GetFocusedRow() as GroupRow)?.Cases.ConvertAll(item =>
            new SourceRow(item, item.TrackingNumber, item.ReceivedAt.LocalDateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                item.PreviousTrackingNumber ?? "—", item.Diagnosis ?? "—"));
        UpdateActions();
    }

    private void UpdateActions()
    {
        refresh.Enabled = !busy;
        review.Enabled = !busy && SelectedSource?.Case.PreviousId is not null;
    }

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
    private sealed record SourceRow(ReportCase Case, string TrackingNumber, string Received, string PreviousTrackingNumber, string Diagnosis);
}
