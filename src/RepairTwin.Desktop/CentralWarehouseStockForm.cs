using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;

namespace RepairTwin.Desktop;

internal sealed class CentralWarehouseStockForm : XtraForm
{
    private readonly CentralIntakeClient client;
    private readonly LookUpEdit warehouse = new() { Dock = DockStyle.Fill, AccessibleName = "Depo seçimi" };
    private readonly GridControl grid = new() { Dock = DockStyle.Fill, AccessibleName = "Depodaki parçalar" };
    private readonly GridView stock = new();
    private readonly LabelControl message = new() { Dock = DockStyle.Fill };
    private readonly SimpleButton refresh = new() { Text = "Yenile", Width = 90, Height = 32 };
    private readonly SimpleButton next = new() { Text = "Sonraki sayfa", Width = 115, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private bool busy;
    private int? afterPartId;

    public CentralWarehouseStockForm(CentralIntakeClient client, int companyId, int branchId)
    {
        this.client = client;
        Text = "Merkezî depo stoku";
        ClientSize = new Size(860, 470);
        MinimumSize = new Size(735, 380);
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

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var scope = new LabelControl { Text = $"Şirket {companyId}  ·  Şube {branchId}", Dock = DockStyle.Fill };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        buttons.Controls.AddRange([refresh, next, close]);
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(warehouse, 0, 1);
        layout.Controls.Add(grid, 0, 2);
        layout.Controls.Add(message, 0, 3);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);

        Shown += async (_, _) => await LoadAsync(reloadList: true);
        refresh.Click += async (_, _) => await LoadAsync(reloadList: true);
        next.Click += async (_, _) => await LoadAsync(cursor: afterPartId);
        warehouse.EditValueChanged += async (_, _) => await LoadAsync();
        FormClosing += (_, args) => args.Cancel = busy;
        CancelButton = close;
        UpdateActions();
    }

    private async Task LoadAsync(bool reloadList = false, int? cursor = null)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        var selected = warehouse.EditValue as int?;
        afterPartId = null;
        grid.DataSource = null;
        message.Text = "Depo stoku yükleniyor…";
        UpdateActions();
        try
        {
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

            var page = await client.ReadWarehouseStockAsync(id, cursor);
            afterPartId = page.AfterPartId;
            grid.DataSource = page.Items.Select(item => new StockRow(item.Sku, item.Name, item.OnHand, item.Reserved,
                item.Available, item.ReorderPoint, item.RequiresReorder ? "İkmal gerekli" : "")).ToList();
            message.Text = page.Items.Count == 0 ? "Bu depoda gösterilecek parça yok." : $"{page.Items.Count} parça";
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
                HttpStatusCode.NotFound => "Depo bulunamadı. Listeyi yenileyin.",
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

    private void UpdateActions()
    {
        warehouse.Enabled = !busy && warehouse.Properties.DataSource is IReadOnlyCollection<CentralWarehouse> { Count: > 0 };
        refresh.Enabled = close.Enabled = !busy;
        next.Enabled = !busy && afterPartId.HasValue;
    }

    private sealed record StockRow(string Sku, string Name, int OnHand, int Reserved, int Available, int? ReorderPoint, string SupplyStatus);
}
