using System.Globalization;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed class QuoteForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private readonly int workOrderId;
    private readonly ComboBoxEdit versions = new() { Dock = DockStyle.Fill, AccessibleName = "Teklif sürümü" };
    private readonly LabelControl statusLabel = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl totalLabel = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly TextEdit decisionNote = new() { Dock = DockStyle.Fill, AccessibleName = "Müşteri karar notu" };
    private readonly GridControl lineGrid = new() { Dock = DockStyle.Fill, AccessibleName = "Teklif kalemleri" };
    private readonly GridView lineView = new();
    private readonly SimpleButton reload = Button("Yenile", 88);
    private readonly SimpleButton newVersion = Button("Yeni teklif", 115);
    private readonly SimpleButton addLine = Button("Kalem ekle", 100);
    private readonly SimpleButton editLine = Button("Düzenle", 88);
    private readonly SimpleButton deleteLine = Button("Çıkar", 75);
    private readonly SimpleButton cancelDraft = Button("Vazgeç", 85);
    private readonly SimpleButton submit = Button("Teklifi kaydet", 112);
    private readonly SimpleButton approve = Button("Onayı kaydet", 112);
    private readonly SimpleButton reject = Button("Reddi kaydet", 112);
    private List<ServiceQuote> quotes = [];
    private List<QuoteLineInput>? draft;
    private int? draftBaseVersion;
    private bool workOrderOpen;
    private bool busy;
    private bool loadingVersions;

    public QuoteForm(DbContextOptions<RepairTwinDbContext> options, int workOrderId, string trackingNumber)
    {
        this.options = options;
        this.workOrderId = workOrderId;
        Text = $"Teklif ve müşteri onayı · {trackingNumber}";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(860, 580);
        MinimumSize = new Size(755, 485);
        MinimizeBox = false;
        ShowInTaskbar = false;
        BuildLayout(trackingNumber);

        Shown += async (_, _) => await RunAsync(workspace => ReloadAsync(workspace));
        reload.Click += async (_, _) => await RunAsync(workspace => ReloadAsync(workspace));
        versions.SelectedIndexChanged += (_, _) =>
        {
            if (!loadingVersions)
            {
                decisionNote.Text = SelectedQuote?.DecisionNote ?? string.Empty;
                Render();
            }
        };
        newVersion.Click += (_, _) => StartDraft();
        addLine.Click += (_, _) => EditDraftLine(null);
        editLine.Click += (_, _) => EditDraftLine(lineView.GetFocusedRow() as QuoteRow);
        deleteLine.Click += (_, _) =>
        {
            if (draft is not null && lineView.GetFocusedRow() is QuoteRow row)
            {
                draft.RemoveAt(row.Index);
                Render();
            }
        };
        cancelDraft.Click += (_, _) =>
        {
            draft = null;
            decisionNote.Text = SelectedQuote?.DecisionNote ?? string.Empty;
            Render();
        };
        submit.Click += async (_, _) => await SubmitAsync();
        approve.Click += async (_, _) => await DecideAsync(approved: true);
        reject.Click += async (_, _) => await DecideAsync(approved: false);
        lineView.FocusedRowChanged += (_, _) => UpdateActions();
        FormClosing += (_, args) =>
        {
            if (busy)
            {
                args.Cancel = true;
            }
            else if (draft is not null && MessageBox.Show(this, "Kaydedilmemiş teklif kapatılsın mı?", "Teklif",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                args.Cancel = true;
            }
        };
        Render();
    }

    private ServiceQuote? SelectedQuote => versions.SelectedIndex >= 0 && versions.SelectedIndex < quotes.Count
        ? quotes[versions.SelectedIndex] : null;

    private void BuildLayout(string trackingNumber)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(20, 14, 20, 12),
            BackColor = Color.FromArgb(245, 248, 250)
        };
        foreach (var height in new[] { 46, 42, 34, -1, 38, 40, 42, 28 })
        {
            layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        var title = new LabelControl { Text = $"{trackingNumber} · Teklifler", Dock = DockStyle.Fill };
        title.Appearance.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
        layout.Controls.Add(title, 0, 0);

        versions.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        versions.Properties.NullText = "Kayıtlı teklif yok";
        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
        toolbar.Controls.Add(versions, 0, 0);
        toolbar.Controls.Add(newVersion, 1, 0);
        toolbar.Controls.Add(reload, 2, 0);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(statusLabel, 0, 2);

        lineGrid.MainView = lineView;
        lineGrid.ViewCollection.Add(lineView);
        lineView.OptionsBehavior.Editable = false;
        lineView.OptionsView.ShowGroupPanel = false;
        lineView.OptionsView.ShowIndicator = false;
        lineView.OptionsSelection.EnableAppearanceFocusedCell = false;
        lineView.RowHeight = 34;
        lineView.Columns.AddVisible(nameof(QuoteRow.Kind), "Tür").Width = 79;
        lineView.Columns.AddVisible(nameof(QuoteRow.Description), "Açıklama").Width = 254;
        AddNumericColumn(nameof(QuoteRow.Quantity), "Adet", 63);
        AddNumericColumn(nameof(QuoteRow.UnitPrice), "Birim fiyat (TL)", 110, monetary: true);
        AddNumericColumn(nameof(QuoteRow.Total), "Tutar (TL)", 110, monetary: true);
        layout.Controls.Add(lineGrid, 0, 3);

        var lineActions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        lineActions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        lineActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        lineActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        lineActions.Controls.Add(Buttons(addLine, editLine, deleteLine), 0, 0);
        totalLabel.Appearance.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        totalLabel.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        lineActions.Controls.Add(totalLabel, 1, 0);
        layout.Controls.Add(lineActions, 0, 4);

        decisionNote.Properties.MaxLength = ServiceQuote.DecisionNoteLimit;
        decisionNote.Properties.NullValuePrompt = "Müşteri karar notu (isteğe bağlı)";
        layout.Controls.Add(decisionNote, 0, 5);
        layout.Controls.Add(Buttons(submit, cancelDraft, approve, reject), 0, 6);
        layout.Controls.Add(message, 0, 7);
        Controls.Add(layout);
    }

    private void AddNumericColumn(string name, string caption, int width, bool monetary = false)
    {
        var column = lineView.Columns.AddVisible(name, caption);
        column.Width = width;
        column.AppearanceCell.TextOptions.HAlignment = HorzAlignment.Far;
        if (monetary)
        {
            column.DisplayFormat.FormatType = FormatType.Numeric;
            column.DisplayFormat.Format = Turkish;
            column.DisplayFormat.FormatString = "N2";
        }
    }

    private async Task ReloadAsync(QuoteWorkspace workspace, int? versionToSelect = null)
    {
        quotes = await workspace.ListAsync(workOrderId);
        workOrderOpen = await workspace.IsWorkOrderOpenAsync(workOrderId);
        draft = null;
        loadingVersions = true;
        try
        {
            versions.Properties.Items.Clear();
            foreach (var quote in quotes)
            {
                versions.Properties.Items.Add($"Sürüm {quote.Version} · {StatusText(quote.Status)}");
            }

            var selected = versionToSelect is null ? 0 : quotes.FindIndex(quote => quote.Version == versionToSelect);
            versions.SelectedIndex = quotes.Count == 0 ? -1 : Math.Max(0, selected);
        }
        finally
        {
            loadingVersions = false;
        }
        decisionNote.Text = SelectedQuote?.DecisionNote ?? string.Empty;
        Render();
    }

    private void StartDraft()
    {
        var latest = quotes.FirstOrDefault();
        draftBaseVersion = latest?.Version;
        draft = latest is null ? [] : latest.Lines.Select(Input).ToList();
        decisionNote.Text = string.Empty;
        Render();
        SetMessage(latest is null ? "Teklife bir parça ya da işçilik kalemi ekleyin." : "Önceki sürümün kalemleri taslağa kopyalandı.");
    }

    private void EditDraftLine(QuoteRow? selected)
    {
        if (draft is null || (selected is null && draft.Count >= ServiceQuote.MaxLines))
        {
            return;
        }
        using var dialog = new QuoteLineDialog(selected is null ? null : draft[selected.Index]);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Value is not { } input)
        {
            return;
        }

        if (selected is null)
        {
            draft.Add(input);
        }
        else
        {
            draft[selected.Index] = input;
        }
        Render();
    }

    private Task SubmitAsync() => RunAsync(async workspace =>
    {
        if (draft is null)
        {
            return;
        }
        var version = await workspace.SubmitAsync(workOrderId, draftBaseVersion, draft);
        // The write succeeded even if the refreshed list cannot be read.
        draft = null;
        await ReloadAsync(workspace, version);
        SetMessage($"Sürüm {version} oluşturuldu. Müşteri kararı bekleniyor.");
    });

    private async Task DecideAsync(bool approved)
    {
        if (SelectedQuote is not { } selected)
        {
            return;
        }
        var action = approved ? "onaylansın" : "reddedilsin";
        if (MessageBox.Show(this, $"Sürüm {selected.Version} müşterinin beyanına göre {action} mı?",
                "Müşteri kararı", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        await RunAsync(async workspace =>
        {
            await workspace.RecordDecisionAsync(workOrderId, selected.Id, approved, decisionNote.Text);
            await ReloadAsync(workspace, selected.Version);
            SetMessage("Müşteri kararı kaydedildi.");
        });
    }

    private void Render()
    {
        var selected = SelectedQuote;
        IReadOnlyList<QuoteLineInput> lines = draft ?? selected?.Lines.Select(Input).ToList() ?? [];
        lineGrid.DataSource = lines.Select((line, index) => new QuoteRow(index,
            line.Kind == QuoteLineKind.Part ? "Parça" : "İşçilik", line.Description, line.Quantity,
            line.UnitPriceMinor / 100m, line.Quantity * line.UnitPriceMinor / 100m)).ToList();
        totalLabel.Text = $"Toplam  {lines.Sum(line => line.Quantity * line.UnitPriceMinor / 100m).ToString("C2", Turkish)}";
        statusLabel.Text = draft is not null ? "Taslak · henüz kaydedilmedi" :
            selected is null ? "İş emrinde kayıtlı teklif yok." : Describe(selected);
        UpdateActions();
    }

    private void UpdateActions()
    {
        var editing = draft is not null;
        var canDecide = !busy && !editing && workOrderOpen && SelectedQuote?.Status == QuoteStatus.AwaitingDecision;
        var lineSelected = lineView.GetFocusedRow() is QuoteRow;
        reload.Enabled = !busy && !editing;
        versions.Enabled = reload.Enabled && quotes.Count > 0;
        newVersion.Enabled = !busy && workOrderOpen && !editing && quotes.FirstOrDefault()?.Status != QuoteStatus.AwaitingDecision;
        newVersion.Text = quotes.Count == 0 ? "Yeni teklif" : "Yeni sürüm";
        addLine.Enabled = !busy && editing && draft!.Count < ServiceQuote.MaxLines;
        editLine.Enabled = !busy && editing && lineSelected;
        deleteLine.Enabled = editLine.Enabled;
        cancelDraft.Enabled = !busy && editing;
        submit.Enabled = !busy && editing && draft!.Count > 0;
        approve.Enabled = canDecide;
        reject.Enabled = canDecide;
        decisionNote.Properties.ReadOnly = !canDecide;
    }

    private async Task RunAsync(Func<QuoteWorkspace, Task> operation)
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
            await operation(new QuoteWorkspace(db, TimeProvider.System));
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            SetMessage(RepairTwin.Application.UserMessage.From(error), isError: true);
        }
        catch (DbUpdateConcurrencyException)
        {
            SetMessage("Teklif başka bir işlemde değişti. Güncel teklifleri yeniden yükleyin.", isError: true);
        }
        catch (Exception error) when (error is SqliteException or DbUpdateException)
        {
            SetMessage("Teklif veritabanı işlemi tamamlanamadı. Erişimi kontrol edip yeniden deneyin.", isError: true);
        }
        finally
        {
            busy = false;
            Render();
        }
    }

    private void SetMessage(string value, bool isError = false)
    {
        message.Text = value;
        message.ForeColor = isError ? Color.DarkRed : Color.FromArgb(0, 111, 101);
    }

    private static QuoteLineInput Input(QuoteLine line) => new(line.Kind, line.Description, line.Quantity, line.UnitPriceMinor);

    private static string Describe(ServiceQuote quote)
    {
        var created = quote.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish);
        var decision = quote.DecidedAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish);
        return $"Sürüm {quote.Version} · {StatusText(quote.Status)} · Oluşturma {created}" +
            (decision is null ? string.Empty : $" · Karar {decision}");
    }

    private static string StatusText(QuoteStatus status) => status switch
    {
        QuoteStatus.Approved => "Onaylandı",
        QuoteStatus.Rejected => "Reddedildi",
        _ => "Karar bekliyor"
    };

    private static FlowLayoutPanel Buttons(params Control[] buttons)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(buttons);
        return panel;
    }

    private static SimpleButton Button(string title, int width) => new() { Text = title, Width = width, Height = 32 };

    private sealed record QuoteRow(int Index, string Kind, string Description, int Quantity, decimal UnitPrice, decimal Total);
}
