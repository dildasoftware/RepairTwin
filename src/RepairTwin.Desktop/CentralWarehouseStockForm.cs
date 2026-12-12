using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralWarehouseStockForm : XtraForm
{
    private readonly CentralIntakeClient client;
    private readonly string? trackingNumber;
    private readonly LookUpEdit warehouse = new() { Dock = DockStyle.Fill, AccessibleName = "Depo seçimi" };
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Depodaki parçalar" };
    private readonly GridView stock = new();
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly SimpleButton refresh = new() { Text = "Yenile", Width = 90, Height = 32 };
    private readonly SimpleButton next = new() { Text = "Sonraki sayfa", Width = 115, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private readonly SpinEdit quantity = new() { Width = 94, AccessibleName = "Hareket adedi" };
    private readonly SimpleButton reserve = new() { Text = "Ayır", Width = 72, Height = 29 };
    private readonly SimpleButton consume = new() { Text = "Kullan", Width = 84, Height = 29 };
    private readonly SimpleButton release = new() { Text = "Ayırmayı kaldır", Width = 115, Height = 29 };
    private readonly SimpleButton retryMovement = new() { Text = "Aynı işlemi yeniden dene", Width = 168, Height = 29, Visible = false };
    private CentralWorkOrderStockView? workOrder;
    private PendingMovement? pendingMovement;
    private bool busy;
    private int? afterPartId;
    private int? currentCursor;

    public CentralWarehouseStockForm(CentralIntakeClient client, int companyId, int branchId, string? trackingNumber = null)
    {
        this.client = client;
        this.trackingNumber = trackingNumber;
        Text = trackingNumber is null ? "Merkezî depo stoku" : $"{trackingNumber} · İş emri parçaları";
        ClientSize = new Size(trackingNumber is null ? 860 : 1030, 470);
        MinimumSize = new Size(trackingNumber is null ? 735 : 930, 380);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        warehouse.Properties.DisplayMember = nameof(CentralWarehouse.Name);
        warehouse.Properties.ValueMember = nameof(CentralWarehouse.Id);
        warehouse.Properties.NullText = "Depo seçin";
        warehouse.Properties.Columns.Add(new LookUpColumnInfo(nameof(CentralWarehouse.Code), "Kod", 80));
        warehouse.Properties.Columns.Add(new LookUpColumnInfo(nameof(CentralWarehouse.Name), "Depo", 250));

        grid.MainView = stock;
        grid.ViewCollection.Add(stock);
        stock.OptionsBehavior.Editable = false;
        stock.OptionsView.ShowGroupPanel = false;
        stock.OptionsView.ShowIndicator = false;
        stock.OptionsCustomization.AllowSort = false;
        stock.RowHeight = 30;
        stock.Columns.AddVisible(nameof(StockRow.Sku), "Parça kodu").Width = 115;
        stock.Columns.AddVisible(nameof(StockRow.Name), "Parça adı").Width = 189;
        stock.Columns.AddVisible(nameof(StockRow.OnHand), "Fiziksel").Width = 64;
        stock.Columns.AddVisible(nameof(StockRow.Reserved), "Ayrılan").Width = 63;
        stock.Columns.AddVisible(nameof(StockRow.Available), "Kullanılabilir").Width = 88;
        stock.Columns.AddVisible(nameof(StockRow.ReorderPoint), "İkmal eşiği").Width = 78;
        stock.Columns.AddVisible(nameof(StockRow.SupplyStatus), "İkmal durumu").Width = 110;
        if (trackingNumber is not null)
        {
            stock.Columns.AddVisible(nameof(StockRow.ReservedForOrder), "İşe ayrılan").Width = 88;
            stock.Columns.AddVisible(nameof(StockRow.UsedForOrder), "İşte kullanılan").Width = 106;
        }
        stock.FocusedRowChanged += (_, _) => UpdateActions();
        quantity.Properties.MinValue = 1;
        quantity.Properties.MaxValue = StockPart.StockLimit;
        quantity.Properties.IsFloatValue = false;
        quantity.Value = 1;
        quantity.EditValueChanged += (_, _) => UpdateActions();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, trackingNumber is null ? 0 : 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var scope = new LabelControl { Text = $"Şirket {companyId}  ·  Şube {branchId}", Dock = DockStyle.Fill };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        buttons.Controls.AddRange([refresh, next, close]);
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(warehouse, 0, 1);
        layout.Controls.Add(grid, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Visible = trackingNumber is not null };
        actions.Controls.AddRange([new LabelControl { Text = "Adet", AutoSizeMode = LabelAutoSizeMode.Default, Margin = new Padding(3, 8, 5, 0) },
            quantity, reserve, consume, release, retryMovement]);
        layout.Controls.Add(actions, 0, 3);
        layout.Controls.Add(message, 0, 4);
        layout.Controls.Add(buttons, 0, 5);
        Controls.Add(layout);

        Shown += async (_, _) => await LoadAsync(reloadList: true);
        refresh.Click += async (_, _) => await LoadAsync(reloadList: true);
        next.Click += async (_, _) => await LoadAsync(cursor: afterPartId);
        warehouse.EditValueChanged += async (_, _) => await LoadAsync();
        reserve.Click += async (_, _) => await SubmitMovementAsync(PartMovementKind.Reservation);
        consume.Click += async (_, _) => await SubmitMovementAsync(PartMovementKind.Consumption);
        release.Click += async (_, _) => await SubmitMovementAsync(PartMovementKind.Release);
        retryMovement.Click += async (_, _) => await SubmitMovementAsync();
        FormClosing += (_, args) =>
        {
            args.Cancel = busy;
            if (!args.Cancel && pendingMovement is not null && args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = XtraMessageBox.Show(this, "Parça hareketinin sonucu doğrulanmadı. Pencereyi kapatmak istiyor musunuz?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes;
            }
        };
        CancelButton = close;
        UpdateActions();
    }

    private async Task LoadAsync(bool reloadList = false, int? cursor = null)
    {
        if (busy || pendingMovement is not null)
        {
            return;
        }

        busy = true;
        UpdateActions();
        try
        {
            await LoadPageAsync(reloadList, cursor);
        }
        catch (HttpRequestException error)
        {
            if (error.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                warehouse.Properties.DataSource = null;
                warehouse.EditValue = null;
            }
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu şubede depo stoklarını görme yetkiniz yok.",
                HttpStatusCode.NotFound => "Depo veya atanmış iş emri bulunamadı. Listeyi yenileyin.",
                _ => "Depo stoku alınamadı. Bağlantıyı kontrol edin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Depo stoku alınamadı. Biraz sonra yenileyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private async Task LoadPageAsync(bool reloadList, int? cursor, string? confirmation = null)
    {
        var selected = warehouse.EditValue as int?;
        afterPartId = null;
        currentCursor = cursor;
        workOrder = null;
        grid.DataSource = null;
        message.Text = confirmation ?? "Depo stoku yükleniyor…";
        if (reloadList)
        {
            warehouse.Properties.DataSource = null;
            var choices = await client.ListWarehousesAsync();
            warehouse.Properties.DataSource = choices;
            var current = choices.FirstOrDefault(item => item.Id == selected) ?? choices.FirstOrDefault();
            warehouse.EditValue = selected = current?.Id;
        }
        if (selected is not int id)
        {
            message.Text = "Bu şubeye tanımlı depo yok.";
            return;
        }

        List<StockRow> rows;
        if (trackingNumber is { } tracking)
        {
            workOrder = await client.ReadWorkOrderStockAsync(tracking, id, cursor);
            afterPartId = workOrder.Page.AfterPartId;
            rows = workOrder.Page.Items.Select(item => new StockRow(item.Stock, item.ReservedForOrder, item.UsedForOrder)).ToList();
        }
        else
        {
            var page = await client.ReadWarehouseStockAsync(id, cursor);
            afterPartId = page.AfterPartId;
            rows = page.Items.Select(item => new StockRow(item)).ToList();
        }

        grid.DataSource = rows;
        message.Text = confirmation ?? (workOrder?.Page.QuoteApprovalRequired == true ? "Parça kullanımı için güncel teklifin onayı gerekir." :
            rows.Count == 0 ? "Bu depoda gösterilecek parça yok." : $"{rows.Count} parça");
    }

    private async Task SubmitMovementAsync(PartMovementKind? kind = null)
    {
        if (busy || trackingNumber is not { } tracking)
        {
            return;
        }
        if (pendingMovement is null)
        {
            if (kind is not { } requested || workOrder is not { Page.CanMove: true } view ||
                stock.GetFocusedRow() is not StockRow row || !HasQuantity(row, requested) ||
                (requested == PartMovementKind.Consumption && view.Page.QuoteApprovalRequired))
            {
                return;
            }

            var command = new RecordCentralPartMovement(Guid.NewGuid(), view.Page.Warehouse.Id, row.Stock.PartId, requested, (int)quantity.Value);
            pendingMovement = new PendingMovement(command, view.VersionTag);
        }

        var operation = pendingMovement;
        busy = true;
        UpdateActions();
        try
        {
            await client.RecordPartMovementAsync(tracking, operation.VersionTag, operation.Command);
            pendingMovement = null;
            await LoadPageAsync(reloadList: false, currentCursor, "Parça hareketi kaydedildi.");
        }
        catch (Exception error) when (pendingMovement is null &&
            error is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Parça hareketi kaydedildi. Güncel stok alınamadı. Listeyi yenileyin.";
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or
            HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed or HttpStatusCode.PreconditionRequired)
        {
            pendingMovement = null;
            workOrder = null;
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Bu parça işlemi için yetkiniz yok. Oturumu kontrol edin.",
                HttpStatusCode.PreconditionFailed => "Servis sürümü değişti. Listeyi yenileyin.",
                HttpStatusCode.Conflict => "Hareket uygulanamadı. İş emrini ve güncel miktarları kontrol etmek için listeyi yenileyin.",
                _ => "Parça hareketi reddedildi. Listeyi yenileyin."
            };
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Hareketin sonucu doğrulanamadı. Aynı işlemi yeniden deneyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        var ready = !busy && pendingMovement is null;
        warehouse.Enabled = ready && warehouse.Properties.DataSource is IReadOnlyCollection<CentralWarehouse> { Count: > 0 };
        refresh.Enabled = ready;
        close.Enabled = !busy;
        next.Enabled = ready && afterPartId.HasValue;
        var row = stock.GetFocusedRow() as StockRow;
        quantity.Enabled = ready && workOrder?.Page.CanMove == true && row is not null;
        reserve.Enabled = quantity.Enabled && HasQuantity(row!, PartMovementKind.Reservation);
        release.Enabled = quantity.Enabled && HasQuantity(row!, PartMovementKind.Release);
        consume.Enabled = release.Enabled && workOrder?.Page.QuoteApprovalRequired == false;
        retryMovement.Visible = pendingMovement is not null;
        retryMovement.Enabled = !busy && pendingMovement is not null;
    }

    private bool HasQuantity(StockRow row, PartMovementKind kind) =>
        quantity.Value >= 1 && quantity.Value <= (kind == PartMovementKind.Reservation ? row.Available : row.ReservedForOrder);

    private sealed record PendingMovement(RecordCentralPartMovement Command, EntityTagHeaderValue VersionTag);

    private sealed record StockRow(CentralStockItem Stock, int ReservedForOrder = 0, int UsedForOrder = 0)
    {
        public string Sku => Stock.Sku;
        public string Name => Stock.Name;
        public int OnHand => Stock.OnHand;
        public int Reserved => Stock.Reserved;
        public int Available => Stock.Available;
        public int? ReorderPoint => Stock.ReorderPoint;
        public string SupplyStatus => Stock.RequiresReorder ? "İkmal gerekli" : "";
    }
}
