using System.Globalization;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed class ServiceHistoryForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private readonly int requestId;
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Cihazın önceki servis kayıtları" };
    private readonly GridView view = new();
    private readonly DateEdit endsOn = new() { Width = 142, AccessibleName = "Garanti bitiş günü" };
    private readonly SimpleButton issue = new() { Text = "Garanti kaydet", Width = 120, Height = 32 };
    private readonly TextEdit reason = new() { Dock = DockStyle.Fill, AccessibleName = "Garanti bağlantısı gerekçesi" };
    private readonly SimpleButton link = new() { Text = "Seçili onarıma bağla", Dock = DockStyle.Fill };
    private readonly LabelControl warrantyText = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly MemoEdit details = new() { Dock = DockStyle.Fill, AccessibleName = "Önceki onarım ayrıntısı" };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private DeviceServiceHistory? history;
    private bool busy;

    public ServiceHistoryForm(DbContextOptions<RepairTwinDbContext> options, int requestId, string trackingNumber)
    {
        this.options = options;
        this.requestId = requestId;
        Text = $"{trackingNumber} · Cihaz geçmişi ve garanti";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(740, 520);
        ClientSize = new Size(860, 610);
        MinimizeBox = false;
        ShowInTaskbar = false;
        BuildLayout();

        Shown += async (_, _) => await RunAsync(ReloadAsync);
        view.FocusedRowChanged += (_, _) => UpdateActions();
        issue.Click += async (_, _) => await IssueAsync();
        link.Click += async (_, _) => await LinkAsync();
        FormClosing += (_, args) => args.Cancel = busy;
        UpdateActions();
    }

    private HistoryRow? Selected => view.GetFocusedRow() as HistoryRow;

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 10), ColumnCount = 1, RowCount = 8,
            BackColor = Color.FromArgb(245, 248, 250)
        };
        foreach (var height in new[] { 42, 43, 42, 25, -1, 76, 39, 30 })
        {
            layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        var title = new LabelControl { Text = Text, Dock = DockStyle.Fill };
        title.Appearance.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        layout.Controls.Add(title, 0, 0);
        warrantyText.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
        layout.Controls.Add(warrantyText, 0, 1);
        endsOn.Properties.AllowNullInput = DefaultBoolean.True;
        endsOn.Properties.NullText = "Bitiş günü seçin";
        // Kutu boş açılır; kullanıcı gün seçmeden garanti kaydedilemez.
        endsOn.EditValue = null;
        var issueRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        issueRow.Controls.AddRange([new LabelControl { Text = "Garanti bitişi", Margin = new Padding(0, 8, 7, 0) }, endsOn, issue]);
        layout.Controls.Add(issueRow, 0, 2);
        layout.Controls.Add(new LabelControl { Text = "Önceki servis kayıtları" }, 0, 3);
        grid.MainView = view;
        grid.ViewCollection.Add(view);
        view.OptionsBehavior.Editable = false;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.RowHeight = 31;
        view.Columns.AddVisible(nameof(HistoryRow.TrackingNumber), "Takip no").Width = 105;
        view.Columns.AddVisible(nameof(HistoryRow.Received), "Kabul günü").Width = 105;
        view.Columns.AddVisible(nameof(HistoryRow.Fault), "Şikâyet").Width = 245;
        view.Columns.AddVisible(nameof(HistoryRow.Delivered), "Teslim günü").Width = 105;
        view.Columns.AddVisible(nameof(HistoryRow.WarrantyEnd), "Garanti bitişi").Width = 105;
        layout.Controls.Add(grid, 0, 4);
        details.Properties.ReadOnly = true;
        layout.Controls.Add(details, 0, 5);
        reason.Properties.MaxLength = WarrantyReturn.NoteLimit;
        reason.Properties.NullValuePrompt = "Garantiye bağlama gerekçesi";
        var linkRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        linkRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        linkRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166));
        linkRow.Controls.Add(reason, 0, 0);
        linkRow.Controls.Add(link, 1, 0);
        layout.Controls.Add(linkRow, 0, 6);
        layout.Controls.Add(message, 0, 7);
        Controls.Add(layout);
    }

    private async Task ReloadAsync(ServiceHistoryWorkspace workspace)
    {
        history = await workspace.LoadAsync(requestId);
        var currentWarranty = history.Warranty is { } warranty
            ? $"Bu onarımın garantisi {DateText(warranty.StartsOn)}–{DateText(warranty.EndsOn)}."
            : "Bu onarım için garanti kaydı yok.";
        var returnText = history.Return is { } item ? $"  Bağlı onarım RT-{item.OriginalServiceRequestId:D6}." : string.Empty;
        warrantyText.Text = currentWarranty + returnText;
        warrantyText.ToolTip = history.Return?.Note ?? string.Empty;
        grid.DataSource = history.EarlierServices.ConvertAll(entry => new HistoryRow(entry.Request.Id,
            entry.Request.TrackingNumber, DateText(DateOnly.FromDateTime(entry.Request.ReceivedAt.LocalDateTime)),
            entry.Request.FaultDescription, entry.Request.History.SingleOrDefault(change => change.Status == ServiceStatus.Delivered) is { } delivery
                ? DateText(DateOnly.FromDateTime(delivery.ChangedAt.LocalDateTime)) : "—", DateText(entry.Warranty?.EndsOn),
            entry.Request.RepairNote, entry.CanLink));
    }

    private Task IssueAsync()
    {
        if (endsOn.EditValue is not DateTime day)
        {
            SetMessage("Garanti bitiş gününü seçin.", isError: true);
            return Task.CompletedTask;
        }
        return RunAsync(async workspace =>
        {
            await workspace.IssueWarrantyAsync(requestId, DateOnly.FromDateTime(day));
            await ReloadAsync(workspace);
            SetMessage("Onarımın garanti süresi kaydedildi.");
        });
    }

    private Task LinkAsync() => Selected is not { CanLink: true } selected ? Task.CompletedTask : RunAsync(async workspace =>
    {
        await workspace.LinkReturnAsync(requestId, selected.Id, reason.Text);
        reason.Text = string.Empty;
        await ReloadAsync(workspace);
        SetMessage("Servis kaydı önceki onarıma garanti kapsamında bağlandı.");
    });

    private async Task RunAsync(Func<ServiceHistoryWorkspace, Task> operation)
    {
        if (busy)
        {
            return;
        }
        busy = true;
        UpdateActions();
        try
        {
            await using var db = new RepairTwinDbContext(options);
            await operation(new ServiceHistoryWorkspace(db));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SetMessage(RepairTwin.Application.UserMessage.From(error), isError: true);
        }
        catch (Exception error) when (error is SqliteException or DbUpdateException)
        {
            SetMessage("Garanti bilgileri işlenemedi. Kaydı yeniden açıp tekrar deneyin.", isError: true);
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        var selected = Selected;
        issue.Enabled = !busy && history is { Current.Status: ServiceStatus.Delivered, Warranty: null };
        endsOn.Properties.ReadOnly = !issue.Enabled;
        link.Enabled = !busy && selected?.CanLink == true;
        reason.Properties.ReadOnly = !link.Enabled;
        details.Text = selected is null ? string.Empty : $"{selected.Fault}{Environment.NewLine}{selected.RepairNote}";
    }

    private void SetMessage(string value, bool isError = false)
    {
        message.Text = value;
        message.ForeColor = isError ? Color.DarkRed : Color.FromArgb(0, 111, 101);
    }

    private static string DateText(DateOnly? day) => day?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "—";

    private sealed record HistoryRow(int Id, string TrackingNumber, string Received, string Fault, string Delivered,
        string WarrantyEnd, string? RepairNote, bool CanLink);
}
