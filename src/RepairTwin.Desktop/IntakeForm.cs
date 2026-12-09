using System.Globalization;
using DevExpress.XtraEditors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed partial class IntakeForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private bool ready;
    private bool busy;
    private ServiceRequest? selectedRequest;

    public IntakeForm(DbContextOptions<RepairTwinDbContext> options)
    {
        this.options = options;
        BuildLayout();

        Shown += async (_, _) => await RunAsync(async workspace =>
        {
            await workspace.MigrateAsync();
            await LoadCustomersAsync(workspace);
            await ReloadRequestsAsync(workspace);
            ready = true;
        });
        customerSelect.EditValueChanged += async (_, _) =>
            await RunAsync(workspace => LoadDevicesAsync(workspace));
        newCustomerButton.Click += async (_, _) => await AddCustomerAsync();
        newDeviceButton.Click += async (_, _) => await AddDeviceAsync();
        editDeviceButton.Click += async (_, _) => await EditDeviceAsync();
        deleteDeviceButton.Click += async (_, _) => await DeleteDeviceAsync();
        deviceSelect.EditValueChanged += (_, _) => UpdateActions();
        openButton.Click += async (_, _) => await OpenRequestAsync();
        inspectionButton.Click += async (_, _) => await BeginInspectionAsync();
        searchButton.Click += async (_, _) => await FindRequestAsync();
        searchInput.KeyDown += async (_, key) =>
        {
            if (key.KeyCode == Keys.Enter)
            {
                key.SuppressKeyPress = true;
                await FindRequestAsync();
            }
        };
        requestView.FocusedRowChanged += async (_, _) => await LoadFocusedRequestAsync();
        UpdateActions();
    }

    private int? CustomerId => customerSelect.EditValue is int id ? id : null;
    private int? DeviceId => deviceSelect.EditValue is int id ? id : null;

    private async Task LoadCustomersAsync(IntakeWorkspace workspace, int? selectedId = null)
    {
        customerSelect.Properties.DataSource = await workspace.ListCustomersAsync();
        customerSelect.EditValue = selectedId;
        await LoadDevicesAsync(workspace);
    }

    private async Task LoadDevicesAsync(IntakeWorkspace workspace, int? selectedId = null)
    {
        deviceSelect.EditValue = null;
        deviceSelect.Properties.DataSource = CustomerId is int customerId
            ? (await workspace.ListDevicesAsync(customerId)).ConvertAll(device => new DeviceOption(
                device.Id, device.SerialNumber is null ? device.Model : $"{device.Model} ({device.SerialNumber})"))
            : new List<DeviceOption>();
        deviceSelect.EditValue = selectedId;
    }

    private async Task AddCustomerAsync()
    {
        using var dialog = new CatalogDialog("Müşteri ekle", "Ad soyad", "Telefon (isteğe bağlı)",
            Customer.NameLimit, Customer.PhoneLimit);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        await RunAsync(async workspace =>
        {
            var customerId = await workspace.AddCustomerAsync(dialog.RequiredValue, dialog.OptionalValue);
            await LoadCustomersAsync(workspace, customerId);
            SetMessage("Müşteri kaydedildi. Cihazı seçin veya ekleyin.");
        });
    }

    private async Task AddDeviceAsync()
    {
        if (CustomerId is not int customerId)
        {
            SetMessage("Önce müşteriyi seçin.", isError: true);
            return;
        }

        using var dialog = new CatalogDialog("Cihaz ekle", "Marka / model", "Seri numarası (isteğe bağlı)",
            Device.ModelLimit, Device.SerialNumberLimit);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        await RunAsync(async workspace =>
        {
            var deviceId = await workspace.AddDeviceAsync(customerId, dialog.RequiredValue, dialog.OptionalValue);
            await LoadDevicesAsync(workspace, deviceId);
            SetMessage("Cihaz kaydedildi.");
        });
    }

    private Task OpenRequestAsync()
    {
        if (DeviceId is not int deviceId)
        {
            SetMessage("Bir cihaz seçin.", isError: true);
            deviceSelect.Focus();
            return Task.CompletedTask;
        }

        if (string.IsNullOrWhiteSpace(faultInput.Text))
        {
            SetMessage("Arıza açıklamasını girin.", isError: true);
            faultInput.Focus();
            return Task.CompletedTask;
        }

        return RunAsync(async workspace =>
        {
            var request = await workspace.Intake.OpenAsync(deviceId, faultInput.Text);
            faultInput.Text = string.Empty;
            await ReloadRequestsAsync(workspace, request.TrackingNumber);
            ShowDetails(request);
            SetMessage($"{request.TrackingNumber} numaralı servis kaydı açıldı.");
        });
    }

    private Task EditDeviceAsync() => RunAsync(async workspace =>
    {
        if (DeviceId is not int deviceId)
        {
            return;
        }

        var device = await workspace.FindDeviceAsync(deviceId);
        if (device is null)
        {
            await LoadDevicesAsync(workspace);
            SetMessage("Seçilen cihaz kaydı bulunamadı.", isError: true);
            return;
        }

        using var dialog = new CatalogDialog("Cihazı düzenle", "Marka / model", "Seri numarası (isteğe bağlı)",
            Device.ModelLimit, Device.SerialNumberLimit, device.Model, device.SerialNumber);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        await workspace.UpdateDeviceAsync(deviceId, dialog.RequiredValue, dialog.OptionalValue);
        await LoadDevicesAsync(workspace, deviceId);
        await ReloadRequestsAsync(workspace, selectedRequest?.TrackingNumber);
        SetMessage("Cihaz bilgileri güncellendi.");
    });

    private async Task DeleteDeviceAsync()
    {
        if (DeviceId is not int deviceId ||
            MessageBox.Show(this, $"“{deviceSelect.Text}” cihazı silinsin mi?", "Cihazı sil",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        await RunAsync(async workspace =>
        {
            await workspace.DeleteDeviceAsync(deviceId);
            await LoadDevicesAsync(workspace);
            SetMessage("Cihaz silindi.");
        });
    }

    private Task FindRequestAsync() => RunAsync(async workspace =>
    {
        var request = await workspace.Intake.FindAsync(searchInput.Text);
        if (request is null)
        {
            SetMessage(string.IsNullOrWhiteSpace(searchInput.Text)
                ? "Bir takip numarası girin."
                : "Bu takip numarasına ait servis kaydı bulunamadı.", isError: true);
            return;
        }

        FocusRequest(request.TrackingNumber);
        ShowDetails(request);
        SetMessage($"{request.TrackingNumber} bulundu.");
    });

    private Task LoadFocusedRequestAsync()
    {
        if (requestView.GetFocusedRow() is not TicketRow row)
        {
            return Task.CompletedTask;
        }

        return RunAsync(async workspace => ShowDetails(await workspace.Intake.FindAsync(row.TrackingNumber)));
    }

    private Task BeginInspectionAsync()
    {
        if (selectedRequest?.TrackingNumber is not string trackingNumber)
        {
            return Task.CompletedTask;
        }

        return RunAsync(async workspace =>
        {
            if (!await workspace.Intake.BeginInspectionAsync(trackingNumber))
            {
                SetMessage("Servis kaydı bulunamadı.", isError: true);
                return;
            }

            var request = await workspace.Intake.FindAsync(trackingNumber);
            await ReloadRequestsAsync(workspace, trackingNumber);
            ShowDetails(request);
            SetMessage($"{trackingNumber} için inceleme başladı.");
        });
    }

    private async Task ReloadRequestsAsync(IntakeWorkspace workspace, string? trackingNumber = null)
    {
        var rows = (await workspace.ListRequestsAsync()).ConvertAll(item => new TicketRow(
            item.TrackingNumber, item.CustomerName, item.DeviceModel, StatusText(item.Status), LocalTime(item.ReceivedAt)));
        requestGrid.DataSource = rows;
        recordCount.Text = $"{rows.Count} kayıt";
        emptyList.Visible = rows.Count == 0;
        if (trackingNumber is not null)
        {
            FocusRequest(trackingNumber);
        }
        else if (rows.Count > 0)
        {
            ShowDetails(await workspace.Intake.FindAsync(rows[0].TrackingNumber));
        }
        else
        {
            tabs.SelectedTabPage = newRequestPage;
        }
    }

    private void FocusRequest(string trackingNumber)
    {
        var row = requestView.LocateByValue(nameof(TicketRow.TrackingNumber), trackingNumber);
        if (row >= 0)
        {
            requestView.FocusedRowHandle = row;
        }
    }

    private void ShowDetails(ServiceRequest? request)
    {
        selectedRequest = request;
        detailNumber.Text = request?.TrackingNumber ?? "Kayıt seçin";
        detailStatus.Text = request is null ? string.Empty : StatusText(request.Status);
        detailReceived.Text = request is null ? string.Empty : $"Kabul  {LocalTime(request.ReceivedAt)}";
        detailFault.Text = request?.FaultDescription ?? string.Empty;
        historyList.Items.Clear();
        if (request is not null)
        {
            foreach (var change in request.History)
            {
                historyList.Items.Add($"{StatusText(change.Status)}   ·   {LocalTime(change.ChangedAt)}");
            }

            tabs.SelectedTabPage = detailsPage;
        }
    }

    private async Task RunAsync(Func<IntakeWorkspace, Task> operation)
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
            await operation(new IntakeWorkspace(db));
        }
        catch (DbUpdateConcurrencyException)
        {
            SetMessage("Servis kaydı başka bir işlemde değişti. Takip numarasıyla yeniden açın.", isError: true);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SetMessage(error.Message, isError: true);
        }
        catch (Exception error) when (error is SqliteException or DbUpdateException)
        {
            SetMessage("Veritabanı işlemi tamamlanamadı. Dosya erişimini kontrol edip tekrar deneyin.", isError: true);
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        UseWaitCursor = busy;
        workspaceLayout.Enabled = ready && !busy;
        newDeviceButton.Enabled = CustomerId.HasValue;
        deviceSelect.Enabled = CustomerId.HasValue;
        editDeviceButton.Enabled = DeviceId.HasValue;
        deleteDeviceButton.Enabled = DeviceId.HasValue;
        inspectionButton.Enabled = selectedRequest?.Status == ServiceStatus.Received;
    }

    private void SetMessage(string text, bool isError = false)
    {
        message.Text = text;
        message.ForeColor = isError ? Color.FromArgb(152, 38, 49) : Accent;
    }

    private static string LocalTime(DateTimeOffset value) =>
        value.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string StatusText(ServiceStatus status) => status switch
    {
        ServiceStatus.Received => "Alındı",
        ServiceStatus.UnderInspection => "İnceleniyor",
        _ => status.ToString()
    };

    private sealed record DeviceOption(int Id, string DisplayName);
    private sealed record TicketRow(string TrackingNumber, string Customer, string Device, string Status, string Received);
}
