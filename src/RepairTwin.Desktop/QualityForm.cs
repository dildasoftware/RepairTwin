using System.Globalization;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed class QualityForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private readonly int requestId;
    private readonly ListBoxControl history = new() { Dock = DockStyle.Fill, AccessibleName = "Onarım ve test geçmişi" };
    private readonly MemoEdit note = new() { Dock = DockStyle.Fill, AccessibleName = "Kontrol bulgusu" };
    private readonly MemoEdit selectedNote = new() { Dock = DockStyle.Fill, AccessibleName = "Seçili geçmiş kaydın ayrıntısı" };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton save = new() { Text = "Kontrolü kaydet", Width = 128, Height = 32 };
    private readonly SimpleButton reopen = new() { Text = "Atölyeye geri al", Width = 128, Height = 32 };
    private readonly TableLayoutPanel checklist = new() { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
    private readonly List<(QualityTest Test, ComboBoxEdit Input)> inputs = [];
    private readonly List<(string Title, string Detail)> entries = [];
    private bool canReopen;
    private bool canRecord;
    private bool busy;

    public bool ServiceChanged { get; private set; }

    public QualityForm(DbContextOptions<RepairTwinDbContext> options, int requestId, string trackingNumber)
    {
        this.options = options;
        this.requestId = requestId;
        Text = $"{trackingNumber} · Kalite kontrol";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(855, 510);
        ClientSize = new Size(985, 570);
        MinimizeBox = false;
        ShowInTaskbar = false;
        BuildLayout();

        Shown += async (_, _) => await RunAsync(ReloadAsync);
        save.Click += async (_, _) => await RecordAsync();
        reopen.Click += async (_, _) => await ReopenAsync();
        history.SelectedIndexChanged += (_, _) => ShowSelectedNote();
        FormClosing += (_, args) => args.Cancel = busy;
        UpdateActions();
    }

    private void BuildLayout()
    {
        var layout = MakeColumn(46, -1, 42, 42);
        layout.Padding = new Padding(18, 12, 18, 10);
        layout.BackColor = Color.FromArgb(245, 248, 250);

        var heading = new LabelControl { Dock = DockStyle.Fill, Text = Text };
        heading.Appearance.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        layout.Controls.Add(heading, 0, 0);
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        var previous = MakeColumn(28, -1, 26, -1);
        previous.Margin = new Padding(0, 0, 18, 0);
        previous.Controls.Add(new LabelControl { Text = "Onarım ve test geçmişi" }, 0, 0);
        previous.Controls.Add(history, 0, 1);
        previous.Controls.Add(new LabelControl { Text = "Seçili kaydın ayrıntısı" }, 0, 2);
        selectedNote.Properties.ReadOnly = true;
        previous.Controls.Add(selectedNote, 0, 3);
        body.Controls.Add(previous, 0, 0);

        var current = MakeColumn(28, 132, 26, -1);
        current.Controls.Add(new LabelControl { Text = "Yeni kontrol listesi" }, 0, 0);
        checklist.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        checklist.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        current.Controls.Add(checklist, 0, 1);
        current.Controls.Add(new LabelControl { Text = "Bulgu (başarısız kontrolde zorunlu)" }, 0, 2);
        note.Properties.MaxLength = QualityCheck.NoteLimit;
        current.Controls.Add(note, 0, 3);
        body.Controls.Add(current, 1, 0);
        layout.Controls.Add(body, 0, 1);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.AddRange([save, reopen]);
        layout.Controls.Add(actions, 0, 2);
        message.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        layout.Controls.Add(message, 0, 3);
        Controls.Add(layout);
    }

    private async Task ReloadAsync(QualityWorkspace workspace)
    {
        var data = await workspace.LoadAsync(requestId);
        canRecord = data.CanRecord;
        canReopen = data.CanReopen;
        SetChecklist(data.Tests);
        entries.Clear();
        for (var index = data.Repairs.Count - 1; index >= 0; index--)
        {
            var repair = data.Repairs[index];
            foreach (var check in data.Checks.Where(check => check.RepairStatusChangeId == repair.Id))
            {
                AddCheck(check, $"{index + 1}. onarım");
            }
            entries.Add(($"{index + 1}. onarım · {LocalTime(repair.ChangedAt)}", repair.RepairNote ?? "Onarım notu kayıtlı değil."));
        }
        foreach (var check in data.Checks.Where(check => check.RepairStatusChangeId is null))
        {
            AddCheck(check, "Önceki kayıt");
        }

        history.Items.Clear();
        foreach (var entry in entries)
        {
            history.Items.Add(entry.Title);
        }
        history.SelectedIndex = entries.Count == 0 ? -1 : 0;
        ShowSelectedNote();
    }

    private void SetChecklist(IReadOnlyList<QualityTest> tests)
    {
        checklist.SuspendLayout();
        // Dispose the old editors and labels when a saved check refreshes the form.
        while (checklist.Controls.Count > 0)
        {
            checklist.Controls[0].Dispose();
        }
        inputs.Clear();
        checklist.RowStyles.Clear();
        checklist.RowCount = tests.Count;
        foreach (var test in tests)
        {
            var row = inputs.Count;
            var editor = new ComboBoxEdit { Dock = DockStyle.Fill, AccessibleName = test.Label };
            editor.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            editor.Properties.Items.AddRange(["Sonuç seçin", "Geçti", "Kaldı"]);
            editor.SelectedIndex = 0;
            var label = new LabelControl { Dock = DockStyle.Fill, Text = test.Label, AutoSizeMode = LabelAutoSizeMode.None };
            checklist.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / tests.Count));
            checklist.Controls.Add(label, 0, row);
            checklist.Controls.Add(editor, 1, row);
            inputs.Add((test, editor));
        }
        checklist.ResumeLayout();
    }

    private void AddCheck(QualityCheck check, string repair)
    {
        var outcome = check.Passed ? "Başarılı" : "Başarısız";
        var lines = check.Items.OrderBy(item => item.Kind).Select(item => $"{item.Label} · {(item.Passed ? "Geçti" : "Kaldı")}");
        var detail = string.Join(Environment.NewLine, lines.Append(check.Note ?? string.Empty));
        entries.Add(($"{repair} · {outcome} · {LocalTime(check.CheckedAt)}", detail.Trim()));
    }

    private void ShowSelectedNote()
    {
        var index = history.SelectedIndex;
        selectedNote.Text = index >= 0 && index < entries.Count ? entries[index].Detail : string.Empty;
    }

    private Task RecordAsync() => RunAsync(async workspace =>
    {
        var results = inputs.Where(item => item.Input.SelectedIndex is 1 or 2)
            .Select(item => new QualityTestInput(item.Test.Kind, item.Input.SelectedIndex == 1)).ToList();
        await workspace.RecordAsync(requestId, results, note.Text);
        note.Text = string.Empty;
        await ReloadAsync(workspace);
        SetMessage(results.All(result => result.Passed) ? "Kontrol başarılı. Kayıt teslime hazır."
            : "Kontrol başarısız. Düzeltme için cihazı atölyeye geri alın.");
    });

    private Task ReopenAsync() => RunAsync(async workspace =>
    {
        await workspace.ReopenForRepairAsync(requestId);
        ServiceChanged = true;
        await ReloadAsync(workspace);
        SetMessage("Cihaz atölyeye geri alındı. Yeni onarım notunu kayıt detayında girin.");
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
            SetMessage(RepairTwin.Application.UserMessage.From(error), isError: true);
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
        save.Enabled = canRecord && !busy;
        reopen.Enabled = canReopen && !busy;
        checklist.Enabled = save.Enabled;
        note.Properties.ReadOnly = !save.Enabled;
    }

    private static TableLayoutPanel MakeColumn(params int[] heights)
    {
        var column = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = heights.Length, Margin = Padding.Empty };
        foreach (var height in heights)
        {
            column.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 50) : new RowStyle(SizeType.Absolute, height));
        }
        return column;
    }

    private static string LocalTime(DateTimeOffset time) => time.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    private void SetMessage(string value, bool isError = false)
    {
        message.Text = value;
        message.ForeColor = isError ? Color.DarkRed : Color.FromArgb(0, 111, 101);
    }
}
