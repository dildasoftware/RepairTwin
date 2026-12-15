using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using RepairTwin.ApiClient;
using RepairTwin.Application;

namespace RepairTwin.Desktop;

/// <summary>
/// Device DNA / Customer 360 okuma ekranı. Şube kapsamlı cihaz listesini, cihazın müşteri özetini ve servis geçmişini
/// merkezî API'den okur. Hiçbir kayıt yazmaz; seçilen takip numarasını çağıran pencereye döndürür.
/// </summary>
internal sealed class CentralDeviceDirectoryForm : XtraForm
{
    private const int DevicePageSize = 25;
    private const int VisitPageSize = 15;
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly CentralIntakeClient client;
    private readonly GridControl deviceGrid = new() { Dock = DockStyle.Fill, AccessibleName = "Şube cihazları" };
    private readonly GridView devices = new();
    private readonly GridControl visitGrid = new() { Dock = DockStyle.Fill, AccessibleName = "Cihaz servis geçmişi" };
    private readonly GridView visits = new();
    private readonly LabelControl model = Value("Model");
    private readonly LabelControl serial = Value("Seri numarası");
    private readonly LabelControl customer = Value("Müşteri");
    private readonly LabelControl visitMessage = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton refresh = new() { Text = "Yenile", Width = 84, Height = 32 };
    private readonly SimpleButton previousDevices = new() { Text = "Önceki", Width = 84, Height = 32 };
    private readonly SimpleButton nextDevices = new() { Text = "Sonraki", Width = 84, Height = 32 };
    private readonly SimpleButton newestVisits = new() { Text = "En yeni", Width = 84, Height = 32 };
    private readonly SimpleButton olderVisits = new() { Text = "Daha eski", Width = 92, Height = 32 };
    private readonly SimpleButton open = new() { Text = "Kaydı aç", Width = 105, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private readonly List<int?> devicePageStarts = [null];
    private int devicePageIndex;
    private int? nextDevicePage;
    private int visitPageNumber;
    private IntakeQueueCursor? olderVisitPage;
    private int? shownDeviceId;
    private bool loadingDevices;
    private CancellationTokenSource? historyLoad;

    public CentralDeviceDirectoryForm(CentralIntakeClient client, int companyId, int branchId)
    {
        this.client = client;
        Text = "Cihaz ve müşteri geçmişi";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(820, 520);
        ClientSize = new Size(1000, 600);
        ShowInTaskbar = false;
        MinimizeBox = false;

        ConfigureGrid(deviceGrid, devices);
        devices.Columns.AddVisible(nameof(DeviceRow.DeviceId), "Cihaz no").Width = 80;
        devices.Columns.AddVisible(nameof(DeviceRow.Model), "Model").Width = 170;
        devices.Columns.AddVisible(nameof(DeviceRow.Customer), "Müşteri").Width = 170;
        ConfigureGrid(visitGrid, visits);
        visits.Columns.AddVisible(nameof(VisitRow.TrackingNumber), "Takip numarası").Width = 130;
        visits.Columns.AddVisible(nameof(VisitRow.ReceivedAt), "Kabul zamanı").Width = 150;
        visits.Columns.AddVisible(nameof(VisitRow.Status), "Durum").Width = 140;

        devices.FocusedRowChanged += async (_, _) => await ShowFocusedDeviceAsync();
        visits.FocusedRowChanged += (_, _) => UpdateActions();
        visits.DoubleClick += (_, _) => OpenSelected();
        open.Click += (_, _) => OpenSelected();
        refresh.Click += async (_, _) => await LoadDevicesAsync(0, null);
        previousDevices.Click += async (_, _) => await LoadDevicesAsync(devicePageIndex - 1, devicePageStarts[devicePageIndex - 1]);
        nextDevices.Click += async (_, _) => await LoadDevicesAsync(devicePageIndex + 1, nextDevicePage);
        newestVisits.Click += async (_, _) => await LoadHistoryAsync(shownDeviceId, null, 0);
        olderVisits.Click += async (_, _) => await LoadHistoryAsync(shownDeviceId, olderVisitPage, visitPageNumber + 1);
        Shown += async (_, _) => await LoadDevicesAsync(0, null);
        FormClosing += (_, args) =>
        {
            args.Cancel = loadingDevices;
            if (!args.Cancel)
            {
                historyLoad?.Cancel();
            }
        };
        AcceptButton = open;
        CancelButton = close;

        var scope = new LabelControl { Dock = DockStyle.Fill, Text = $"Şirket {companyId}  ·  Şube {branchId}  ·  Yalnızca okuma" };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 8, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        left.Controls.Add(Caption("Şube cihazları"), 0, 0);
        left.Controls.Add(deviceGrid, 0, 1);
        left.Controls.Add(Buttons(refresh, previousDevices, nextDevices), 0, 2);

        var profile = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(10, 6, 10, 6), BackColor = Color.FromArgb(235, 241, 247)
        };
        profile.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        profile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddProfileRow(profile, 0, "Model", model);
        AddProfileRow(profile, 1, "Seri numarası", serial);
        AddProfileRow(profile, 2, "Müşteri", customer);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = new Padding(8, 0, 0, 0) };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        right.Controls.Add(Caption("Device DNA · müşteri özeti"), 0, 0);
        right.Controls.Add(profile, 0, 1);
        right.Controls.Add(Caption("Servis geçmişi"), 0, 2);
        right.Controls.Add(visitGrid, 0, 3);
        right.Controls.Add(visitMessage, 0, 4);
        right.Controls.Add(Buttons(open, newestVisits, olderVisits), 0, 5);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        split.Controls.Add(left, 0, 0);
        split.Controls.Add(right, 1, 0);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(split, 0, 1);
        layout.Controls.Add(message, 0, 2);
        layout.Controls.Add(Buttons(close), 0, 3);
        Controls.Add(layout);
        ClearProfile("Soldan bir cihaz seçin.");
        UpdateActions();
    }

    public string? TrackingNumber { get; private set; }

    private async Task LoadDevicesAsync(int targetIndex, int? afterDeviceId)
    {
        if (loadingDevices)
        {
            return;
        }

        loadingDevices = true;
        CancelHistory();
        deviceGrid.DataSource = null;
        nextDevicePage = null;
        ClearProfile("");
        message.Text = "Cihazlar yükleniyor…";
        UpdateActions();
        try
        {
            var page = await client.ReadDevicesAsync(afterDeviceId, DevicePageSize);
            devicePageIndex = targetIndex;
            devicePageStarts.RemoveRange(targetIndex, devicePageStarts.Count - targetIndex);
            devicePageStarts.Add(afterDeviceId);
            nextDevicePage = page.AfterDeviceId;
            deviceGrid.DataSource = page.Items.Select(item => new DeviceRow(item.DeviceId, item.Model,
                item.CustomerName ?? "Bağlı müşteri yok", item)).ToList();
            message.Text = page.Items.Count == 0
                ? "Bu şubede listelenecek cihaz yok."
                : $"Cihaz sayfası {devicePageIndex + 1}  ·  {page.Items.Count} cihaz";
            if (page.Items.Count == 0)
            {
                ClearProfile("Gösterilecek cihaz yok.");
            }
        }
        catch (HttpRequestException error)
        {
            devicePageIndex = 0;
            devicePageStarts.RemoveRange(1, devicePageStarts.Count - 1);
            message.Text = DescribeHttpError(error, "Cihaz listesi");
            ClearProfile("Cihaz listesi alınamadı.");
        }
        catch (Exception error) when (IsReadFailure(error))
        {
            devicePageIndex = 0;
            devicePageStarts.RemoveRange(1, devicePageStarts.Count - 1);
            message.Text = "Cihaz listesi alınamadı. Biraz sonra yenileyin.";
            ClearProfile("Cihaz listesi alınamadı.");
        }
        finally
        {
            loadingDevices = false;
            UpdateActions();
        }

        await ShowFocusedDeviceAsync();
    }

    private async Task ShowFocusedDeviceAsync()
    {
        if (loadingDevices)
        {
            return;
        }

        if (devices.GetFocusedRow() is not DeviceRow row)
        {
            CancelHistory();
            UpdateActions();
            return;
        }

        if (row.DeviceId == shownDeviceId)
        {
            return;
        }

        ShowProfile(row.Profile);
        await LoadHistoryAsync(row.DeviceId, null, 0);
    }

    private async Task LoadHistoryAsync(int? deviceId, IntakeQueueCursor? before, int pageNumber)
    {
        if (deviceId is not int id || loadingDevices)
        {
            return;
        }

        CancelHistory();
        var load = new CancellationTokenSource();
        historyLoad = load;
        shownDeviceId = id;
        olderVisitPage = null;
        visitGrid.DataSource = null;
        visitMessage.Text = "Servis geçmişi yükleniyor…";
        UpdateActions();
        try
        {
            var history = await client.ReadDeviceHistoryAsync(id, before, VisitPageSize, load.Token);
            if (!ReferenceEquals(historyLoad, load))
            {
                return;
            }

            ShowProfile(history.Device);
            visitPageNumber = pageNumber;
            olderVisitPage = history.NextCursor;
            visitGrid.DataSource = history.Visits.Select(visit => new VisitRow(visit.TrackingNumber,
                visit.ReceivedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish), CentralIntakeForm.StatusLabel(visit.Status))).ToList();
            visitMessage.Text = history.Visits.Count == 0
                ? "Bu cihaz için kayıtlı servis ziyareti yok."
                : $"Geçmiş sayfası {visitPageNumber + 1}  ·  {history.Visits.Count} ziyaret  ·  En yeni önce";
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            return;
        }
        catch (HttpRequestException error) when (ReferenceEquals(historyLoad, load))
        {
            visitMessage.Text = error.StatusCode == HttpStatusCode.NotFound
                ? "Bu cihaz şubenizde bulunamadı. Listeyi yenileyin."
                : DescribeHttpError(error, "Servis geçmişi");
        }
        catch (Exception error) when (IsReadFailure(error) && ReferenceEquals(historyLoad, load))
        {
            visitMessage.Text = "Servis geçmişi alınamadı. Biraz sonra yeniden deneyin.";
        }
        catch (Exception error) when ((error is HttpRequestException || IsReadFailure(error)) && !ReferenceEquals(historyLoad, load))
        {
            // Daha yeni bir cihaz seçimi bu yanıtı geçersiz kıldı; eski hatayı ekranda göstermeyiz.
        }
        finally
        {
            if (ReferenceEquals(historyLoad, load))
            {
                historyLoad = null;
                UpdateActions();
            }

            load.Dispose();
        }
    }

    private void OpenSelected()
    {
        if (!loadingDevices && historyLoad is null && visits.GetFocusedRow() is VisitRow row)
        {
            TrackingNumber = row.TrackingNumber;
            DialogResult = DialogResult.OK;
        }
    }

    private void CancelHistory()
    {
        historyLoad?.Cancel();
        historyLoad = null;
    }

    private void ShowProfile(CentralDeviceProfile device)
    {
        model.Text = device.Model;
        serial.Text = string.IsNullOrWhiteSpace(device.SerialNumber) ? "Kayıtlı değil" : device.SerialNumber;
        customer.Text = device is { CustomerId: int customerId, CustomerName: { } name }
            ? $"{name}  ·  Müşteri no {customerId.ToString(Turkish)}"
            : "Bağlı müşteri yok (eski cihaz kaydı)";
    }

    private void ClearProfile(string note)
    {
        shownDeviceId = null;
        olderVisitPage = null;
        visitPageNumber = 0;
        model.Text = serial.Text = customer.Text = "—";
        visitGrid.DataSource = null;
        visitMessage.Text = note;
    }

    private void UpdateActions()
    {
        var historyBusy = historyLoad is not null;
        refresh.Enabled = !loadingDevices;
        previousDevices.Enabled = !loadingDevices && devicePageIndex > 0;
        nextDevices.Enabled = !loadingDevices && nextDevicePage is not null;
        newestVisits.Enabled = !loadingDevices && !historyBusy && shownDeviceId is not null && visitPageNumber > 0;
        olderVisits.Enabled = !loadingDevices && !historyBusy && olderVisitPage is not null;
        open.Enabled = !loadingDevices && !historyBusy && visits.GetFocusedRow() is VisitRow;
        close.Enabled = !loadingDevices;
    }

    private static string DescribeHttpError(HttpRequestException error, string subject) => error.StatusCode switch
    {
        HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
        HttpStatusCode.Forbidden => "Bu şubenin cihaz ve müşteri bilgilerini görme yetkiniz yok.",
        HttpStatusCode.NotFound => $"{subject} için PostgreSQL pilot API’sini kullanın.",
        HttpStatusCode.BadRequest => $"{subject} isteği sunucu tarafından reddedildi. Listeyi yenileyin.",
        _ => $"{subject} alınamadı. Bağlantıyı kontrol edip yenileyin."
    };

    private static bool IsReadFailure(Exception error) =>
        error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException;

    private static void ConfigureGrid(GridControl grid, GridView view)
    {
        grid.MainView = view;
        grid.ViewCollection.Add(view);
        view.OptionsBehavior.Editable = false;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.OptionsCustomization.AllowSort = false;
        view.RowHeight = 30;
    }

    private static void AddProfileRow(TableLayoutPanel layout, int row, string title, LabelControl value)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));
        layout.Controls.Add(new LabelControl { Text = title, Dock = DockStyle.Fill }, 0, row);
        layout.Controls.Add(value, 1, row);
    }

    private static LabelControl Value(string accessibleName)
    {
        var label = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AccessibleName = accessibleName };
        label.Appearance.FontStyleDelta = FontStyle.Bold;
        return label;
    }

    private static LabelControl Caption(string text)
    {
        var label = new LabelControl { Text = text, Dock = DockStyle.Fill };
        label.Appearance.FontStyleDelta = FontStyle.Bold;
        return label;
    }

    private static FlowLayoutPanel Buttons(params Control[] buttons)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(buttons);
        return panel;
    }

    private sealed record DeviceRow(int DeviceId, string Model, string Customer, CentralDeviceProfile Profile);

    private sealed record VisitRow(string TrackingNumber, string ReceivedAt, string Status);
}
