using System.Globalization;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed class InventoryForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private readonly int? workOrderId;
    private readonly GridControl partsGrid = new() { Dock = DockStyle.Fill, AccessibleName = "Parça kataloğu" };
    private readonly GridView partsView = new();
    private readonly GridControl movementsGrid = new() { Dock = DockStyle.Fill, AccessibleName = "Parça hareketleri" };
    private readonly GridView movementsView = new();
    private readonly SpinEdit quantity = new() { Width = 83, AccessibleName = "İşlem adedi" };
    private readonly SimpleButton addPart = MakeButton("Parça ekle");
    private readonly SimpleButton receive = MakeButton("Stok girişi");
    private readonly SimpleButton setThreshold = MakeButton("İkmal eşiği", 115);
    private readonly CheckEdit criticalOnly = new() { Width = 155, Text = "Yalnız kritik stok", AccessibleName = "Yalnız kritik stok" };
    private readonly SimpleButton reserve = MakeButton("Parça ayır");
    private readonly SimpleButton release = MakeButton("Rezervasyonu çöz", 130);
    private readonly SimpleButton consume = MakeButton("Kullan");
    private readonly SimpleButton returnPart = MakeButton("İade al");
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl movementTitle = new() { Text = "Son 100 hareket", Dock = DockStyle.Fill };
    private bool busy;
    private bool workOrderOpen;

    public InventoryForm(DbContextOptions<RepairTwinDbContext> options, int? workOrderId = null, string? trackingNumber = null)
    {
        this.options = options;
        this.workOrderId = workOrderId;
        Text = trackingNumber is null ? "Yedek parça stoku" : $"{trackingNumber} · İş emri parçaları";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(780, 535);
        ClientSize = new Size(955, 680);
        MinimizeBox = false;
        ShowInTaskbar = false;
        BuildLayout();

        Shown += async (_, _) => await RunAsync(workspace => ReloadAsync(workspace));
        partsView.FocusedRowChanged += async (_, _) => await RunAsync(LoadMovementsAsync);
        addPart.Click += async (_, _) => await AddPartAsync();
        receive.Click += async (_, _) => await ApplyAsync(PartMovementKind.Receipt);
        setThreshold.Click += async (_, _) => await SetThresholdAsync();
        criticalOnly.CheckedChanged += async (_, _) => await RunAsync(workspace => ReloadAsync(workspace));
        reserve.Click += async (_, _) => await ApplyAsync(PartMovementKind.Reservation);
        release.Click += async (_, _) => await ApplyAsync(PartMovementKind.Release);
        consume.Click += async (_, _) => await ApplyAsync(PartMovementKind.Consumption);
        returnPart.Click += async (_, _) => await ApplyAsync(PartMovementKind.Return);
        FormClosing += (_, args) => args.Cancel = busy;
        UpdateActions();
    }

    private PartRow? SelectedPart => partsView.GetFocusedRow() as PartRow;

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(18, 12, 18, 10),
            BackColor = Color.FromArgb(245, 248, 250)
        };
        foreach (var style in new[] { new RowStyle(SizeType.Absolute, 42), new RowStyle(SizeType.Absolute, 45),
            new RowStyle(SizeType.Percent, 54), new RowStyle(SizeType.Absolute, 33), new RowStyle(SizeType.Percent, 46),
            new RowStyle(SizeType.Absolute, workOrderId.HasValue ? 43 : 0), new RowStyle(SizeType.Absolute, 30) })
        {
            layout.RowStyles.Add(style);
        }
        var heading = new LabelControl { Dock = DockStyle.Fill, Text = Text };
        heading.Appearance.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
        layout.Controls.Add(heading, 0, 0);

        quantity.Properties.IsFloatValue = false;
        quantity.Properties.MinValue = 1;
        quantity.Properties.MaxValue = StockPart.StockLimit;
        quantity.Value = 1;
        var mainActions = Row(new LabelControl { Text = "İşlem adedi", Margin = new Padding(2, 8, 7, 0) },
            quantity, addPart, receive);
        if (!workOrderId.HasValue)
        {
            mainActions.Controls.AddRange([setThreshold, criticalOnly]);
        }
        layout.Controls.Add(mainActions, 0, 1);

        BindGrid(partsGrid, partsView);
        partsView.Columns.AddVisible(nameof(PartRow.Code), "Parça kodu").Width = 110;
        partsView.Columns.AddVisible(nameof(PartRow.Name), "Parça").Width = 217;
        partsView.Columns.AddVisible(nameof(PartRow.OnHand), "Fiziksel").Width = 74;
        partsView.Columns.AddVisible(nameof(PartRow.Reserved), "Ayrılmış").Width = 74;
        partsView.Columns.AddVisible(nameof(PartRow.Available), "Kullanılabilir").Width = 92;
        if (workOrderId.HasValue)
        {
            partsView.Columns.AddVisible(nameof(PartRow.OrderReserved), "Bu işe ayrılan").Width = 104;
            partsView.Columns.AddVisible(nameof(PartRow.OrderUsed), "Bu işte kullanılan").Width = 112;
        }
        else
        {
            partsView.Columns.AddVisible(nameof(PartRow.ReorderThreshold), "İkmal eşiği").Width = 94;
            partsView.Columns.AddVisible(nameof(PartRow.ReorderStatus), "Stok durumu").Width = 108;
        }
        layout.Controls.Add(partsGrid, 0, 2);
        movementTitle.Appearance.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        layout.Controls.Add(movementTitle, 0, 3);

        BindGrid(movementsGrid, movementsView);
        movementsView.Columns.AddVisible(nameof(MovementRow.Time), "Tarih ve saat").Width = 150;
        movementsView.Columns.AddVisible(nameof(MovementRow.Kind), "Hareket").Width = 210;
        movementsView.Columns.AddVisible(nameof(MovementRow.Quantity), "Adet").Width = 80;
        movementsView.Columns.AddVisible(nameof(MovementRow.Order), "Servis kaydı").Width = 140;
        layout.Controls.Add(movementsGrid, 0, 4);
        if (workOrderId.HasValue)
        {
            layout.Controls.Add(Row(reserve, release, consume, returnPart), 0, 5);
        }
        layout.Controls.Add(message, 0, 6);
        Controls.Add(layout);
    }

    private async Task ReloadAsync(PartInventoryWorkspace workspace, int? selectedId = null)
    {
        var partId = selectedId ?? SelectedPart?.Id;
        var allocations = workOrderId is int orderId
            ? (await workspace.ListAllocationsAsync(orderId)).ToDictionary(item => item.StockPartId)
            : new Dictionary<int, PartAllocation>();
        var parts = await workspace.ListPartsAsync();
        var visibleParts = criticalOnly.Checked ? parts.Where(part => part.NeedsReorder) : parts;
        var rows = visibleParts.Select(part =>
        {
            var allocation = allocations.GetValueOrDefault(part.Id);
            return new PartRow(part.Id, part.Code, part.Name, part.OnHand, part.Reserved, part.Available,
                allocation?.Reserved ?? 0, allocation?.Used ?? 0, part.ReorderThreshold,
                part.NeedsReorder ? "Kritik" : part.ReorderThreshold.HasValue ? "Yeterli" : "Eşik yok");
        }).ToList();
        partsGrid.DataSource = rows;
        if (partId is int id && rows.SingleOrDefault(part => part.Id == id) is { } previous)
        {
            var row = partsView.LocateByValue(nameof(PartRow.Code), previous.Code);
            if (row >= 0)
            {
                partsView.FocusedRowHandle = row;
            }
        }
        await LoadMovementsAsync(workspace);
    }

    private async Task LoadMovementsAsync(PartInventoryWorkspace workspace)
    {
        var selected = SelectedPart;
        var movements = selected is null ? [] : await workspace.ListMovementsAsync(selected.Id);
        movementsGrid.DataSource = movements.ConvertAll(item => new MovementRow(
            item.RecordedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture), MovementText(item.Kind),
            item.Quantity, item.WorkOrderId is int id ? FormattableString.Invariant($"RT-{id:D6}") : "—"));
        movementTitle.Text = selected is null ? "Son 100 hareket" : $"{selected.Code} · Son 100 hareket";
    }

    private async Task AddPartAsync()
    {
        using var dialog = new CatalogDialog("Parça ekle", "Parça kodu", "Parça adı", StockPart.CodeLimit, StockPart.NameLimit,
            requireSecondValue: true);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await RunAsync(async workspace =>
            {
                var id = await workspace.AddPartAsync(dialog.RequiredValue, dialog.OptionalValue);
                criticalOnly.Checked = false;
                await ReloadAsync(workspace, id);
                SetMessage("Parça kataloğa eklendi.");
            });
        }
    }

    private async Task SetThresholdAsync()
    {
        if (SelectedPart is not { } part)
        {
            return;
        }

        using var dialog = new StockThresholdForm(part.Code, part.ReorderThreshold);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await RunAsync(async workspace =>
            {
                await workspace.SetReorderThresholdAsync(part.Id, dialog.Threshold);
                await ReloadAsync(workspace, part.Id);
                SetMessage($"{part.Code} · İkmal eşiği güncellendi.");
            });
        }
    }

    private Task ApplyAsync(PartMovementKind kind)
    {
        if (SelectedPart is not { } part)
        {
            return Task.CompletedTask;
        }
        quantity.DoValidate();
        var amount = decimal.ToInt32(quantity.Value);
        return RunAsync(async workspace =>
        {
            if (kind == PartMovementKind.Receipt)
            {
                await workspace.ReceiveAsync(part.Id, amount);
            }
            else if (workOrderId is int id)
            {
                await workspace.ApplyToWorkOrderAsync(id, part.Id, kind, amount);
            }
            await ReloadAsync(workspace, part.Id);
            SetMessage($"{MovementText(kind)} kaydedildi.");
        });
    }

    private async Task RunAsync(Func<PartInventoryWorkspace, Task> operation)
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
            workOrderOpen = workOrderId is int id && await new WorkshopWorkspace(db).IsWorkOrderOpenAsync(id);
            await operation(new PartInventoryWorkspace(db, TimeProvider.System));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        {
            SetMessage(RepairTwin.Application.UserMessage.From(error), isError: true);
        }
        catch (Exception error) when (error is SqliteException or DbUpdateException)
        {
            SetMessage("Stok işlemi kaydedilemedi. Kaydı yeniden açıp tekrar deneyin.", isError: true);
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        var selected = SelectedPart;
        addPart.Enabled = !busy;
        receive.Enabled = !busy && selected is not null;
        setThreshold.Enabled = !busy && selected is not null;
        criticalOnly.Enabled = !busy;
        var canEditOrder = !busy && workOrderOpen && selected is not null;
        reserve.Enabled = canEditOrder && selected!.Available > 0;
        release.Enabled = canEditOrder && selected!.OrderReserved > 0;
        consume.Enabled = release.Enabled;
        returnPart.Enabled = canEditOrder && selected!.OrderUsed > 0;
    }

    private void SetMessage(string value, bool isError = false)
    {
        message.Text = value;
        message.ForeColor = isError ? Color.DarkRed : Color.FromArgb(0, 111, 101);
    }

    private static void BindGrid(GridControl grid, GridView view)
    {
        grid.MainView = view;
        grid.ViewCollection.Add(view);
        view.OptionsBehavior.Editable = false;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.RowHeight = 32;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        row.Controls.AddRange(controls);
        return row;
    }

    private static SimpleButton MakeButton(string text, int width = 100) => new() { Text = text, Width = width, Height = 32 };

    private static string MovementText(PartMovementKind kind) => kind switch
    {
        PartMovementKind.Receipt => "Stok girişi",
        PartMovementKind.Reservation => "Rezervasyon",
        PartMovementKind.Release => "Rezervasyon çözümü",
        PartMovementKind.Consumption => "Onarımda kullanım",
        PartMovementKind.Return => "Stoğa iade",
        _ => kind.ToString()
    };

    private sealed record PartRow(int Id, string Code, string Name, int OnHand, int Reserved, int Available,
        int OrderReserved, int OrderUsed, int? ReorderThreshold, string ReorderStatus);
    private sealed record MovementRow(string Time, string Kind, int Quantity, string Order);
}
