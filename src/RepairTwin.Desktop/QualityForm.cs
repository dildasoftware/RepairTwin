using System.Globalization;
using DevExpress.XtraEditors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed class QualityForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private readonly int requestId;
    private readonly ListBoxControl history = new() { Dock = DockStyle.Fill, AccessibleName = "Kalite kontrol geçmişi" };
    private readonly MemoEdit note = new() { Dock = DockStyle.Fill, AccessibleName = "Kontrol bulgusu" };
    private readonly MemoEdit selectedNote = new() { Dock = DockStyle.Fill, AccessibleName = "Geçmiş kontrol bulgusu" };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton pass = new() { Text = "Başarılı", Width = 108, Height = 32 };
    private readonly SimpleButton fail = new() { Text = "Başarısız", Width = 108, Height = 32 };
    private List<QualityCheck> checks = [];
    private bool canRecord;
    private bool busy;

    public QualityForm(DbContextOptions<RepairTwinDbContext> options, int requestId, string trackingNumber)
    {
        this.options = options;
        this.requestId = requestId;
        Text = $"{trackingNumber} · Kalite kontrol";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(620, 490);
        ClientSize = new Size(710, 520);
        MinimizeBox = false;
        ShowInTaskbar = false;
        BuildLayout();

        Shown += async (_, _) => await RunAsync(ReloadAsync);
        pass.Click += async (_, _) => await RecordAsync(passed: true);
        fail.Click += async (_, _) => await RecordAsync(passed: false);
        history.SelectedIndexChanged += (_, _) => ShowSelectedNote();
        FormClosing += (_, args) => args.Cancel = busy;
        UpdateActions();
    }

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9, Padding = new Padding(18, 12, 18, 10),
            BackColor = Color.FromArgb(245, 248, 250)
        };
        foreach (var height in new[] { 40, 25, -1, 24, 62, 25, 86, 43, 28 })
        {
            layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        var heading = new LabelControl { Dock = DockStyle.Fill, Text = Text };
        heading.Appearance.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(new LabelControl { Text = "Kontrol geçmişi" }, 0, 1);
        layout.Controls.Add(history, 0, 2);
        layout.Controls.Add(new LabelControl { Text = "Seçili kontrolün bulgusu" }, 0, 3);
        selectedNote.Properties.ReadOnly = true;
        layout.Controls.Add(selectedNote, 0, 4);
        layout.Controls.Add(new LabelControl { Text = "Yeni bulgu (başarısız kontrolde zorunlu)" }, 0, 5);
        note.Properties.MaxLength = QualityCheck.NoteLimit;
        layout.Controls.Add(note, 0, 6);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.AddRange([pass, fail]);
        layout.Controls.Add(actions, 0, 7);
        layout.Controls.Add(message, 0, 8);
        Controls.Add(layout);
    }

    private async Task ReloadAsync(QualityWorkspace workspace)
    {
        checks = await workspace.ListAsync(requestId);
        canRecord = await workspace.CanRecordAsync(requestId);
        history.Items.Clear();
        foreach (var check in checks)
        {
            var time = check.CheckedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            history.Items.Add($"{(check.Passed ? "Başarılı" : "Başarısız")}   ·   {time}");
        }
        history.SelectedIndex = checks.Count == 0 ? -1 : 0;
        ShowSelectedNote();
    }

    private void ShowSelectedNote()
    {
        var index = history.SelectedIndex;
        selectedNote.Text = index >= 0 && index < checks.Count ? checks[index].Note ?? string.Empty : string.Empty;
    }

    private Task RecordAsync(bool passed) => RunAsync(async workspace =>
    {
        await workspace.RecordAsync(requestId, passed, note.Text);
        note.Text = string.Empty;
        await ReloadAsync(workspace);
        SetMessage(passed ? "Kalite kontrol başarılı. Kayıt teslime hazır." : "Başarısız kontrol kaydedildi. Teslim engellendi.");
    });

    private async Task RunAsync(Func<QualityWorkspace, Task> operation)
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
            await operation(new QualityWorkspace(db, TimeProvider.System));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SetMessage(error.Message, isError: true);
        }
        catch (Exception error) when (error is SqliteException or DbUpdateException)
        {
            SetMessage("Kalite kontrol kaydedilemedi. Yeniden deneyin.", isError: true);
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        pass.Enabled = canRecord && !busy;
        fail.Enabled = pass.Enabled;
        note.Properties.ReadOnly = !pass.Enabled;
    }

    private void SetMessage(string value, bool isError = false)
    {
        message.Text = value;
        message.ForeColor = isError ? Color.DarkRed : Color.FromArgb(0, 111, 101);
    }
}
