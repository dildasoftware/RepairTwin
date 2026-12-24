using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralQualityForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly CentralIntakeRecord record;
    private readonly TableLayoutPanel tests = new() { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty, AutoScroll = true };
    private readonly List<(QualityTestKind Kind, ComboBoxEdit Input)> outcomes = [];
    private readonly MemoEdit note = new() { Dock = DockStyle.Fill, AccessibleName = "Kalite kontrol bulgusu" };
    private readonly LabelControl heading = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton save = new() { Text = "Kontrolü kaydet", Width = 135, Height = 32 };
    private readonly SimpleButton reload = new() { Text = "Yenile", Width = 88, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 86, Height = 32, DialogResult = DialogResult.Cancel };
    private readonly SimpleButton rework = new() { Text = "Atölyeye geri al", Width = 120, Height = 32 };
    private readonly SimpleButton history = new() { Text = "Kalite geçmişi", Dock = DockStyle.Fill };
    private CentralQualityCheck? current;
    private bool busy;

    public CentralQualityForm(CentralIntakeClient client, CentralIntakeRecord record)
    {
        this.client = client;
        this.record = record;
        Text = $"{record.TrackingNumber} · Kalite kontrol";
        ClientSize = new Size(645, 395);
        MinimumSize = new Size(580, 412);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        note.Properties.MaxLength = QualityCheck.NoteLimit;
        message.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        heading.Appearance.FontStyleDelta = FontStyle.Bold;
        tests.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tests.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([save, close, reload, rework]);
        var summary = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        summary.Controls.Add(heading, 0, 0);
        summary.Controls.Add(history, 1, 0);
        layout.Controls.Add(summary, 0, 0);
        layout.Controls.Add(tests, 0, 1);
        layout.Controls.Add(new LabelControl { Text = "Kontrol bulgusu", Dock = DockStyle.Fill }, 0, 2);
        layout.Controls.Add(note, 0, 3);
        layout.Controls.Add(message, 0, 4);
        layout.Controls.Add(actions, 0, 5);
        Controls.Add(layout);

        Shown += async (_, _) => await RunAsync(ReloadAsync);
        reload.Click += async (_, _) => await RunAsync(ReloadAsync);
        save.Click += async (_, _) => await SaveAsync();
        rework.Click += async (_, _) => await ReturnAsync();
        history.Click += (_, _) =>
        {
            using var dialog = new CentralQualityHistoryForm(client, record.TrackingNumber);
            dialog.ShowDialog(this);
        };
        FormClosing += (_, args) => args.Cancel = busy;
        AcceptButton = save;
        CancelButton = close;
        UpdateActions();
    }

    private async Task ReloadAsync()
    {
        ShowCurrent(await client.ReadQualityAsync(record.TrackingNumber));
    }

    private async Task SaveAsync()
    {
        if (current is not { CanRecord: true } check || outcomes.Any(row => row.Input.SelectedIndex < 1))
        {
            return;
        }

        var results = outcomes.Select(row => new QualityTestInput(row.Kind, row.Input.SelectedIndex == 1)).ToArray();
        try
        {
            QualityCheck.Evaluate(null, results, note.Text);
        }
        catch (ArgumentException error)
        {
            message.Text = UserMessage.From(error);
            return;
        }

        var command = new RecordCentralQualityCheck(check.RepairVersion, results, note.Text);
        var confirmed = false;
        await RunAsync(async () =>
        {
            await client.RecordQualityAsync(record.TrackingNumber, command);
            confirmed = true;
            current = null;
            await ReloadAsync();
            message.Text = "Kalite kontrolü kaydedildi.";
        });
        if (confirmed && current is null)
        {
            message.Text = "Kalite kontrolü kaydedildi. Sonucu görüntülemek için yenileyin.";
        }
    }

    private async Task ReturnAsync()
    {
        var confirmed = false;
        await RunAsync(async () =>
        {
            await client.ReturnForRepairAsync(record);
            confirmed = true;
        });
        if (confirmed)
        {
            DialogResult = DialogResult.Retry;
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
            ClearCurrent();
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu kalite işlemi için yetkiniz yok.",
                HttpStatusCode.NotFound => "Servis kaydı veya kalite işlemi bulunamadı.",
                HttpStatusCode.Conflict => "Onarım sürümü ya da kalite kararı değişti. Güncel kontrolü açmak için yenileyin.",
                _ => "Kalite sonucu doğrulanamadı. Güncel kontrolü açmak için yenileyin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            ClearCurrent();
            message.Text = "Kalite sonucu doğrulanamadı. Biraz sonra yenileyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void ShowCurrent(CentralQualityCheck view)
    {
        ClearCurrent();
        current = view;
        var result = view.Result;
        heading.Text = result is null ? $"Onarım sürümü {view.RepairVersion} · Karar bekliyor" :
            $"Onarım sürümü {view.RepairVersion} · {(result.Passed ? "Başarılı" : "Başarısız")}\r\n" +
            $"{result.CheckedBy} · {result.CheckedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish)}";
        heading.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        note.Text = result?.Note ?? "";
        for (var index = 0; index < view.Checklist.Count; index++)
        {
            var test = view.Checklist[index];
            var recorded = result?.Items.SingleOrDefault(item => item.Kind == test.Kind);
            var input = new ComboBoxEdit { Dock = DockStyle.Fill, AccessibleName = test.Label };
            input.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            input.Properties.Items.AddRange(["Sonuç seçin", "Başarılı", "Başarısız"]);
            input.SelectedIndex = recorded is null ? 0 : recorded.Passed ? 1 : 2;
            input.SelectedIndexChanged += (_, _) => UpdateActions();
            tests.RowCount++;
            tests.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            tests.Controls.Add(new LabelControl { Text = recorded?.Label ?? test.Label, Dock = DockStyle.Fill }, 0, index);
            tests.Controls.Add(input, 1, index);
            outcomes.Add((test.Kind, input));
        }
        message.Text = view.CanRecord ? "Her test için sonuç seçin. Başarısız adımda bulgu yazın." :
            result is null ? "Bu onarımın kalite kararını yetkili personel kaydeder." : "Kayıtlı kalite sonucu gösteriliyor.";
    }

    private void ClearCurrent()
    {
        current = null;
        heading.Text = "Kalite bilgisi yüklenmedi";
        note.Text = "";
        outcomes.Clear();
        while (tests.Controls.Count > 0)
        {
            tests.Controls[0].Dispose();
        }
        tests.RowStyles.Clear();
        tests.RowCount = 0;
    }

    private void UpdateActions()
    {
        var editable = !busy && current is { CanRecord: true };
        reload.Enabled = close.Enabled = !busy;
        history.Enabled = !busy && current is not null;
        save.Enabled = editable && outcomes.Count > 0 && outcomes.All(row => row.Input.SelectedIndex > 0);
        rework.Enabled = !busy && record.Status == ServiceStatus.Repaired && current?.Result is { Passed: false };
        note.Properties.ReadOnly = !editable;
        foreach (var row in outcomes)
        {
            row.Input.Properties.ReadOnly = !editable;
        }
    }
}
