using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralQuoteForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly CentralQuoteDecisionChannel[] Channels =
        [CentralQuoteDecisionChannel.InPerson, CentralQuoteDecisionChannel.Phone, CentralQuoteDecisionChannel.Email];
    private readonly CentralIntakeClient client;
    private readonly string trackingNumber;
    private readonly bool workOrderOpen;
    private readonly LabelControl heading = new() { Dock = DockStyle.Fill };
    private readonly LabelControl total = new() { Dock = DockStyle.Fill };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Teklif kalemleri" };
    private readonly GridView lines = new();
    private readonly ComboBoxEdit channel = new() { Width = 130, AccessibleName = "Müşteri karar kanalı" };
    private readonly TextEdit decisionNote = new() { Dock = DockStyle.Fill, AccessibleName = "Müşteri karar notu" };
    private readonly SimpleButton reload = Button("Güncel teklif", 108);
    private readonly SimpleButton older = Button("Önceki sürüm", 110);
    private readonly SimpleButton newer = Button("Sonraki sürüm", 116);
    private readonly SimpleButton create = Button("Yeni teklif", 95);
    private readonly SimpleButton add = Button("Kalem ekle", 92);
    private readonly SimpleButton edit = Button("Düzenle", 77);
    private readonly SimpleButton remove = Button("Çıkar", 69);
    private readonly SimpleButton abortDraft = Button("Taslağı kapat", 105);
    private readonly SimpleButton submit = Button("Teklifi kaydet", 110);
    private readonly SimpleButton approve = Button("Onayı kaydet", 111);
    private readonly SimpleButton reject = Button("Reddi kaydet", 103);
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 30, DialogResult = DialogResult.Cancel };
    private CentralQuote? latest;
    private CentralQuote? selected;
    private List<QuoteLineInput>? draft;
    private int? draftVersion;
    private bool loaded;
    private bool busy;

    public CentralQuoteForm(CentralIntakeClient client, string trackingNumber, bool workOrderOpen)
    {
        this.client = client;
        this.trackingNumber = trackingNumber;
        this.workOrderOpen = workOrderOpen;
        Text = $"{trackingNumber} · Teklif ve müşteri kararı";
        ClientSize = new Size(880, 510);
        MinimumSize = new Size(790, 430);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        heading.Appearance.FontStyleDelta = FontStyle.Bold;
        total.Appearance.FontStyleDelta = FontStyle.Bold;
        channel.Properties.Items.AddRange(Channels.Select(ChannelText).ToArray());
        channel.Properties.NullText = "Kanal seçin";
        channel.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        decisionNote.Properties.MaxLength = ServiceQuote.DecisionNoteLimit;

        grid.MainView = lines;
        grid.ViewCollection.Add(lines);
        lines.OptionsBehavior.Editable = false;
        lines.OptionsView.ShowGroupPanel = false;
        lines.OptionsView.ShowIndicator = false;
        lines.OptionsCustomization.AllowSort = false;
        lines.RowHeight = 31;
        lines.Columns.AddVisible(nameof(LineRow.Kind), "Tür").Width = 85;
        lines.Columns.AddVisible(nameof(LineRow.Description), "Açıklama").Width = 320;
        lines.Columns.AddVisible(nameof(LineRow.Quantity), "Adet").Width = 68;
        lines.Columns.AddVisible(nameof(LineRow.Price), "Birim fiyat").Width = 112;
        lines.Columns.AddVisible(nameof(LineRow.Total), "Tutar").Width = 118;
        lines.FocusedRowChanged += (_, _) => UpdateActions();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(16) };
        foreach (var height in new[] { 36, 33, -1, 29, 37, 33, 38, 32 })
        {
            layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        layout.Controls.Add(Buttons(reload, older, newer, create), 0, 0);
        layout.Controls.Add(heading, 0, 1);
        layout.Controls.Add(grid, 0, 2);
        layout.Controls.Add(total, 0, 3);
        layout.Controls.Add(Buttons(add, edit, remove, abortDraft, submit), 0, 4);
        var decisionInputs = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        decisionInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        decisionInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        channel.Dock = DockStyle.Fill;
        decisionNote.Properties.NullValuePrompt = "Müşteri karar notu";
        decisionInputs.Controls.Add(channel, 0, 0);
        decisionInputs.Controls.Add(decisionNote, 1, 0);
        layout.Controls.Add(decisionInputs, 0, 5);
        layout.Controls.Add(Buttons(approve, reject, close), 0, 6);
        layout.Controls.Add(message, 0, 7);
        Controls.Add(layout);

        Shown += async (_, _) => await RunAsync(ReloadAsync);
        reload.Click += async (_, _) => await RunAsync(ReloadAsync);
        older.Click += async (_, _) => await RunAsync(() => OpenVersionAsync(-1));
        newer.Click += async (_, _) => await RunAsync(() => OpenVersionAsync(1));
        create.Click += (_, _) =>
        {
            draft = latest?.Lines.Select(line => new QuoteLineInput(line.Kind, line.Description, line.Quantity, line.UnitPriceMinor)).ToList() ?? [];
            draftVersion = latest?.Version;
            message.Text = "";
            Render();
        };
        add.Click += (_, _) => EditLine(null);
        edit.Click += (_, _) => EditLine(lines.GetFocusedRow() as LineRow);
        remove.Click += (_, _) =>
        {
            if (draft is { } list && lines.GetFocusedRow() is LineRow line)
            {
                list.RemoveAt(line.Index);
                Render();
            }
        };
        abortDraft.Click += (_, _) =>
        {
            draft = null;
            SelectQuote(latest);
            message.Text = "";
        };
        submit.Click += async (_, _) => await RunAsync(SubmitAsync);
        approve.Click += async (_, _) => await RunAsync(() => DecideAsync(true));
        reject.Click += async (_, _) => await RunAsync(() => DecideAsync(false));
        channel.SelectedIndexChanged += (_, _) => UpdateActions();
        FormClosing += (_, args) =>
        {
            args.Cancel = busy;
            if (!busy && draft is not null && args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = XtraMessageBox.Show(this, "Kaydedilmemiş teklif kapatılsın mı?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes;
            }
        };
        CancelButton = close;
        Render();
    }

    private async Task ReloadAsync()
    {
        latest = await client.ReadQuoteAsync(trackingNumber);
        loaded = true;
        if (draft is { } current)
        {
            if (latest is { } saved && saved.Version == (draftVersion ?? 0) + 1 && saved.Lines
                .Select(line => new QuoteLineInput(line.Kind, line.Description, line.Quantity, line.UnitPriceMinor)).SequenceEqual(current))
            {
                draft = null;
                SelectQuote(saved);
                message.Text = "Aynı kalemlerle kaydedilmiş teklif bulundu.";
                return;
            }

            message.Text = latest?.Version == draftVersion ? "Taslağın teklif sürümü güncel." :
                "Başka bir teklif sürümü kaydedildi. Taslağı kapatarak güncel teklifi açın.";
            Render();
            return;
        }

        SelectQuote(latest);
        message.Text = "";
    }

    private async Task OpenVersionAsync(int offset)
    {
        if (selected is { } current)
        {
            SelectQuote(await client.ReadQuoteAsync(trackingNumber, current.Version + offset));
            message.Text = "";
        }
    }

    private void SelectQuote(CentralQuote? quote)
    {
        selected = quote;
        channel.SelectedIndex = quote?.Decision is { } decision ? Array.IndexOf(Channels, decision.Channel) : -1;
        decisionNote.Text = quote?.Decision?.Note ?? "";
        Render();
    }

    private void EditLine(LineRow? row)
    {
        if (draft is not { } list)
        {
            return;
        }
        using var editor = new QuoteLineDialog(row is null ? null : list[row.Index]);
        if (editor.ShowDialog(this) != DialogResult.OK || editor.Value is not { } input)
        {
            return;
        }

        if (row is null)
        {
            list.Add(input);
        }
        else
        {
            list[row.Index] = input;
        }
        Render();
    }

    private async Task SubmitAsync()
    {
        if (draft is not { Count: > 0 } list)
        {
            return;
        }

        await client.SubmitQuoteAsync(trackingNumber, new SubmitCentralQuote(draftVersion, list.ToArray()));
        draft = null;
        await RefreshAfterWriteAsync("Teklif kaydedildi.");
    }

    private async Task DecideAsync(bool approved)
    {
        if (selected is not { } quote || channel.SelectedIndex < 0)
        {
            return;
        }

        await client.RecordQuoteDecisionAsync(trackingNumber, quote.Version,
            new RecordCentralQuoteDecision(approved, Channels[channel.SelectedIndex], decisionNote.Text));
        await RefreshAfterWriteAsync("Müşteri kararı kaydedildi.");
    }

    private async Task RefreshAfterWriteAsync(string confirmation)
    {
        loaded = false;
        latest = null;
        SelectQuote(null);
        try
        {
            await ReloadAsync();
            message.Text = confirmation;
        }
        catch (Exception error) when (IsReadError(error))
        {
            message.Text = $"{confirmation} Güncel teklif alınamadı. Listeyi yenileyin.";
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        UpdateActions();
        try
        {
            await action();
        }
        catch (HttpRequestException error)
        {
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => "Bu teklif işlemi için yetkiniz yok.",
                HttpStatusCode.NotFound => "İş emri veya teklif bulunamadı.",
                HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed => "Teklif sürümü veya iş emri durumu değişti. Güncel teklifi açın.",
                _ => "Teklif işlemi doğrulanamadı. Güncel teklifi açıp sonucu kontrol edin."
            };
        }
        catch (Exception error) when (IsReadError(error))
        {
            message.Text = "Teklif işlemi doğrulanamadı. Güncel teklifi açıp sonucu kontrol edin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void Render()
    {
        List<LineRow> rows;
        if (draft is { } editing)
        {
            rows = editing.Select((line, index) => new LineRow(index, line.Kind, line.Description, line.Quantity, line.UnitPriceMinor)).ToList();
            heading.Text = "Yeni teklif taslağı";
        }
        else
        {
            rows = selected?.Lines.Select((line, index) => new LineRow(index, line.Kind, line.Description, line.Quantity, line.UnitPriceMinor)).ToList() ?? [];
            heading.Text = selected is { } quote ? $"Sürüm {quote.Version}  ·  {DecisionText(quote.Decision)}" :
                loaded ? "Kayıtlı teklif yok" : "Teklif bilgisi yüklenmedi";
        }

        grid.DataSource = rows;
        total.Text = rows.Count == 0 ? "" : $"Toplam  {Money(rows.Sum(row => row.Quantity * row.UnitPriceMinor))}";
        UpdateActions();
    }

    private void UpdateActions()
    {
        close.Enabled = !busy;
        reload.Enabled = !busy;
        var browsing = reload.Enabled && draft is null;
        older.Enabled = browsing && selected?.Version > 1;
        newer.Enabled = browsing && selected is { } current && latest is { } last && current.Version < last.Version;
        create.Enabled = browsing && workOrderOpen && loaded && (latest is null || latest.Decision is not null);
        add.Enabled = !busy && draft is { Count: < ServiceQuote.MaxLines };
        edit.Enabled = remove.Enabled = !busy && draft is not null && lines.GetFocusedRow() is LineRow;
        abortDraft.Enabled = !busy && draft is not null;
        submit.Enabled = !busy && draft is { Count: > 0 } && draftVersion == latest?.Version;
        var deciding = browsing && workOrderOpen && selected is { Decision: null } quote && latest?.Version == quote.Version;
        channel.Enabled = deciding;
        decisionNote.Properties.ReadOnly = !deciding;
        approve.Enabled = reject.Enabled = deciding && channel.SelectedIndex >= 0;
    }

    private static string DecisionText(CentralQuoteDecision? decision)
    {
        if (decision is null)
        {
            return "Müşteri kararı bekliyor";
        }

        var outcome = decision.Approved ? "Onaylandı" : "Reddedildi";
        var recorder = decision.RecordedBy is { } staff ? $"  ·  {staff}" : "";
        return $"{outcome}  ·  {ChannelText(decision.Channel)}{recorder}  ·  {decision.RecordedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish)}";
    }

    private static string ChannelText(CentralQuoteDecisionChannel channel) => channel switch
    {
        CentralQuoteDecisionChannel.InPerson => "Yüz yüze",
        CentralQuoteDecisionChannel.Phone => "Telefon",
        CentralQuoteDecisionChannel.Email => "E-posta",
        CentralQuoteDecisionChannel.OnlineLink => "Müşteri, takip bağlantısı",
        _ => ""
    };

    private static bool IsReadError(Exception error) =>
        error is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException;

    private static string Money(long minor) => (minor / 100m).ToString("C2", Turkish);

    private static SimpleButton Button(string text, int width) => new() { Text = text, Width = width, Height = 30 };

    private static FlowLayoutPanel Buttons(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private sealed record LineRow(int Index, QuoteLineKind LineKind, string Description, int Quantity, long UnitPriceMinor)
    {
        public string Kind => LineKind == QuoteLineKind.Part ? "Parça" : "İşçilik";
        public string Price => Money(UnitPriceMinor);
        public string Total => Money(Quantity * UnitPriceMinor);
    }
}
