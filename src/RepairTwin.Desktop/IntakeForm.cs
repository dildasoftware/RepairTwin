using System.Globalization;
using System.Text.Json;
using DevExpress.XtraEditors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal sealed partial class IntakeForm : XtraForm
{
    private readonly DbContextOptions<RepairTwinDbContext> options;
    private static readonly HttpClient summaryHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    }) { Timeout = TimeSpan.FromSeconds(115) };
    private readonly OllamaServiceSummary summaries = new(summaryHttp);
    private bool ready;
    private bool busy;
    private bool summarizing;
    private ServiceRequest? selectedRequest;
    private WorkOrder? selectedWorkOrder;
    private int? conditionDeviceId;
    private IntakeConditionInput? conditionDraft;

    public IntakeForm(DbContextOptions<RepairTwinDbContext> options)
    {
        this.options = options;
        BuildLayout();

        Shown += async (_, _) => await RunAsync(async workspace =>
        {
            await workspace.MigrateAsync();
            await LoadCustomersAsync(workspace);
            await LoadTechniciansAsync(workspace.Workshop);
            await ReloadRequestsAsync(workspace);
            ready = true;
        });
        customerSelect.EditValueChanged += async (_, _) =>
            await RunAsync(workspace => LoadDevicesAsync(workspace));
        newCustomerButton.Click += async (_, _) => await AddCustomerAsync();
        newDeviceButton.Click += async (_, _) => await AddDeviceAsync();
        editDeviceButton.Click += async (_, _) => await EditDeviceAsync();
        deleteDeviceButton.Click += async (_, _) => await DeleteDeviceAsync();
        deviceSelect.EditValueChanged += (_, _) =>
        {
            if (conditionDeviceId != DeviceId)
            {
                conditionDraft = null;
                conditionDeviceId = null;
            }
            UpdateActions();
        };
        openButton.Click += async (_, _) => await OpenRequestAsync();
        captureConditionButton.Click += (_, _) => CaptureIntakeCondition();
        viewConditionButton.Click += (_, _) => ShowIntakeCondition();
        acceptanceReceiptButton.Click += async (_, _) => await SaveReceiptAsync(ServiceReceiptKind.Acceptance);
        deliveryReceiptButton.Click += async (_, _) => await SaveReceiptAsync(ServiceReceiptKind.Delivery);
        closureButton.Click += async (_, _) => await CloseOrShowReasonAsync();
        advanceButton.Click += async (_, _) => await AdvanceRequestAsync();
        summaryButton.Click += async (_, _) => await SummarizeAsync();
        newTechnicianButton.Click += async (_, _) => await AddTechnicianAsync();
        saveWorkOrderButton.Click += async (_, _) => await SaveWorkOrderAsync();
        quoteButton.Click += (_, _) =>
        {
            if (selectedRequest is { } request && selectedWorkOrder is not null)
            {
                using var form = new QuoteForm(options, request.Id, request.TrackingNumber);
                form.ShowDialog(this);
            }
        };
        inventoryButton.Click += (_, _) =>
        {
            using var form = new InventoryForm(options);
            form.ShowDialog(this);
        };
        reportButton.Click += (_, _) =>
        {
            using var form = new WorkshopReportForm(options, summaries);
            form.ShowDialog(this);
        };
        workPartsButton.Click += (_, _) =>
        {
            if (selectedRequest is { } request && selectedWorkOrder is not null)
            {
                using var form = new InventoryForm(options, request.Id, request.TrackingNumber);
                form.ShowDialog(this);
            }
        };
        qualityButton.Click += async (_, _) =>
        {
            if (selectedRequest is { } request)
            {
                using var form = new QualityForm(options, request.Id, request.TrackingNumber);
                form.ShowDialog(this);
                if (form.ServiceChanged)
                {
                    await RunAsync(async workspace =>
                    {
                        await ReloadRequestsAsync(workspace, request.TrackingNumber);
                        await ShowDetailsAsync(workspace, await workspace.Intake.FindAsync(request.TrackingNumber));
                        SetMessage($"{request.TrackingNumber} yeniden onarım için atölyeye alındı.");
                    });
                }
            }
        };
        deviceHistoryButton.Click += (_, _) =>
        {
            if (selectedRequest is { } request)
            {
                using var form = new ServiceHistoryForm(options, request.Id, request.TrackingNumber);
                form.ShowDialog(this);
            }
        };
        queueFilter.SelectedIndexChanged += async (_, _) => await RunAsync(workspace => ReloadRequestsAsync(workspace));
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

        var command = new RegisterServiceRequest(deviceId, faultInput.Text, conditionDraft);
        return RunAsync(async workspace =>
        {
            var trackingNumber = await workspace.Intake.RegisterAsync(command);
            faultInput.Text = string.Empty;
            conditionDraft = null;
            conditionDeviceId = null;
            await ReloadRequestsAsync(workspace, trackingNumber);
            await ShowDetailsAsync(workspace, await workspace.Intake.FindAsync(trackingNumber));
            SetMessage($"{trackingNumber} numaralı servis kaydı açıldı.");
        });
    }

    private void CaptureIntakeCondition()
    {
        if (DeviceId is not int deviceId)
        {
            return;
        }
        using var dialog = new IntakeConditionDialog("Cihaz kabul bilgileri", conditionDraft);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            conditionDraft = dialog.Result;
            conditionDeviceId = deviceId;
            UpdateActions();
        }
    }

    private void ShowIntakeCondition()
    {
        if (selectedRequest is not { } request)
        {
            return;
        }
        if (request.IntakeCondition is not { } condition)
        {
            SetMessage("Bu servis kaydında kabul bilgileri girilmemiş.");
            return;
        }
        using var dialog = new IntakeConditionDialog($"{request.TrackingNumber} · Kabul bilgileri",
            new IntakeConditionInput(condition.Appearance, condition.Accessories, condition.Note), readOnly: true);
        dialog.ShowDialog(this);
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

        if (requestView.LocateByValue(nameof(TicketRow.TrackingNumber), request.TrackingNumber) < 0)
        {
            queueFilter.SelectedIndex = 0;
            await ReloadRequestsAsync(workspace, request.TrackingNumber);
        }
        FocusRequest(request.TrackingNumber);
        await ShowDetailsAsync(workspace, request);
        SetMessage($"{request.TrackingNumber} bulundu.");
    });

    private Task LoadFocusedRequestAsync()
    {
        if (requestView.GetFocusedRow() is not TicketRow row)
        {
            return Task.CompletedTask;
        }

        return RunAsync(async workspace => await ShowDetailsAsync(workspace, await workspace.Intake.FindAsync(row.TrackingNumber)));
    }

    private Task AdvanceRequestAsync()
    {
        if (selectedRequest is not { } current)
        {
            return Task.CompletedTask;
        }

        if (current.Status is (ServiceStatus.UnderInspection or ServiceStatus.Rework) && string.IsNullOrWhiteSpace(repairNoteInput.Text))
        {
            SetMessage("Onarım notunu girin.", isError: true);
            repairNoteInput.Focus();
            return Task.CompletedTask;
        }

        if (current.Status == ServiceStatus.Repaired &&
            MessageBox.Show(this, $"{current.TrackingNumber} numaralı kayıt teslim edildi olarak işaretlensin mi?",
                "Teslimi doğrula", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return Task.CompletedTask;
        }

        var trackingNumber = current.TrackingNumber;
        return RunAsync(async workspace =>
        {
            var updated = current.Status switch
            {
                ServiceStatus.Received => await workspace.Intake.BeginInspectionAsync(trackingNumber),
                ServiceStatus.UnderInspection or ServiceStatus.Rework => await workspace.Intake.CompleteRepairAsync(trackingNumber, repairNoteInput.Text),
                ServiceStatus.Repaired => await workspace.Intake.DeliverAsync(trackingNumber),
                _ => false
            };
            if (!updated)
            {
                SetMessage("Servis kaydı bulunamadı.", isError: true);
                return;
            }

            var request = await workspace.Intake.FindAsync(trackingNumber);
            await ReloadRequestsAsync(workspace, trackingNumber);
            await ShowDetailsAsync(workspace, request);
            SetMessage(request is null ? "Servis durumu güncellendi." : $"{trackingNumber} · {StatusText(request.Status)}");
        });
    }

    private async Task ReloadRequestsAsync(IntakeWorkspace workspace, string? trackingNumber = null)
    {
        var requests = await workspace.ListRequestsAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var openCount = requests.Count(item => !ServiceRequest.IsTerminal(item.Status));
        var lateCount = requests.Count(item => WorkOrder.IsOverdue(item.Status, item.TargetDate, today));
        openTotal.Text = openCount.ToString(CultureInfo.InvariantCulture);
        lateTotal.Text = lateCount.ToString(CultureInfo.InvariantCulture);
        deliveredTotal.Text = (requests.Count - openCount).ToString(CultureInfo.InvariantCulture);

        var filtered = queueFilter.SelectedIndex switch
        {
            1 => requests.Where(item => !ServiceRequest.IsTerminal(item.Status)),
            2 => requests.Where(item => WorkOrder.IsOverdue(item.Status, item.TargetDate, today)),
            3 => requests.Where(item => item.Status == ServiceStatus.Delivered),
            _ => requests
        };
        var rows = filtered.OrderByDescending(item => WorkOrder.IsOverdue(item.Status, item.TargetDate, today))
            .ThenByDescending(item => item.Priority ?? WorkPriority.Normal)
            .ThenByDescending(item => item.ReceivedAt)
            .Select(item => new TicketRow(item.TrackingNumber, item.CustomerName, item.DeviceModel,
                StatusText(item.Status), item.TechnicianName ?? "Atanmadı", PriorityText(item.Priority)))
            .ToList();
        requestGrid.DataSource = rows;
        recordCount.Text = $"{rows.Count} kayıt";
        emptyList.Visible = rows.Count == 0;
        if (trackingNumber is not null)
        {
            FocusRequest(trackingNumber);
        }
        else if (rows.Count > 0)
        {
            await ShowDetailsAsync(workspace, await workspace.Intake.FindAsync(rows[0].TrackingNumber));
        }
        else
        {
            await ShowDetailsAsync(workspace, null);
            tabs.SelectedTabPage = newRequestPage;
        }
    }

    private async Task SummarizeAsync()
    {
        if (selectedRequest is not { } request || summarizing)
        {
            return;
        }

        summarizing = true;
        UpdateActions();
        SetMessage($"{request.TrackingNumber} için yerel özet hazırlanıyor.");
        try
        {
            var summary = await summaries.SummarizeAsync(request.FaultDescription, request.RepairNote);
            if (!IsDisposed)
            {
                SetMessage($"{request.TrackingNumber} için AI özeti hazır.");
                MessageBox.Show(this, summary, $"{request.TrackingNumber} · AI özeti",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            if (!IsDisposed)
            {
                SetMessage("AI özeti alınamadı. Ollama ve gemma3:4b modelini kontrol edin.", isError: true);
            }
        }
        finally
        {
            summarizing = false;
            if (!IsDisposed)
            {
                UpdateActions();
            }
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

    private async Task ShowDetailsAsync(IntakeWorkspace workspace, ServiceRequest? request)
    {
        selectedWorkOrder = request is null ? null : await workspace.Workshop.FindWorkOrderAsync(request.Id);
        selectedRequest = request;
        detailNumber.Text = request?.TrackingNumber ?? "Kayıt seçin";
        detailStatus.Text = request is null ? string.Empty : StatusText(request.Status);
        detailReceived.Text = request is null ? string.Empty : $"Kabul  {LocalTime(request.ReceivedAt)}";
        detailFault.Text = request?.FaultDescription ?? string.Empty;
        repairNoteInput.Text = request?.Status == ServiceStatus.Rework ? string.Empty : request?.RepairNote ?? string.Empty;
        workOrderNumber.Text = request?.TrackingNumber ?? "Servis kaydı seçin";
        ApplyWorkOrder();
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

    private void ApplyWorkOrder()
    {
        technicianSelect.EditValue = selectedWorkOrder?.TechnicianId;
        workPrioritySelect.SelectedIndex = (int)(selectedWorkOrder?.Priority ?? WorkPriority.Normal) - 1;
        categorySelect.SelectedIndex = selectedWorkOrder?.Category is { } category ? (int)category : 0;
        targetDateInput.EditValue = selectedWorkOrder?.TargetDate?.ToDateTime(TimeOnly.MinValue);
        diagnosisInput.Text = selectedWorkOrder?.Diagnosis ?? string.Empty;
    }

    private async Task LoadTechniciansAsync(WorkshopWorkspace workshop, int? selectedId = null)
    {
        technicianSelect.Properties.DataSource = (await workshop.ListTechniciansAsync()).ConvertAll(technician =>
            new TechnicianOption(technician.Id, technician.Specialty is null ? technician.Name : $"{technician.Name} · {technician.Specialty}"));
        technicianSelect.EditValue = selectedId;
    }

    private async Task AddTechnicianAsync()
    {
        using var dialog = new CatalogDialog("Teknisyen ekle", "Ad soyad", "Uzmanlık (isteğe bağlı)",
            Technician.NameLimit, Technician.SpecialtyLimit);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await RunAsync(async workspace =>
            {
                var technicianId = await workspace.Workshop.AddTechnicianAsync(dialog.RequiredValue, dialog.OptionalValue);
                var selection = selectedRequest is { } request && WorkOrder.CanPlan(request.Status)
                    ? technicianId : selectedWorkOrder?.TechnicianId;
                await LoadTechniciansAsync(workspace.Workshop, selection);
                SetMessage("Teknisyen kaydedildi.");
            });
        }
    }

    private Task SaveWorkOrderAsync()
    {
        if (selectedRequest is not { } request)
        {
            return Task.CompletedTask;
        }
        if (technicianSelect.EditValue is not int technicianId)
        {
            SetMessage("İş emri için bir teknisyen seçin.", isError: true);
            technicianSelect.Focus();
            return Task.CompletedTask;
        }

        var targetDate = targetDateInput.EditValue is DateTime date ? DateOnly.FromDateTime(date) : (DateOnly?)null;
        var priority = (WorkPriority)(workPrioritySelect.SelectedIndex + 1);
        var category = categorySelect.SelectedIndex > 0 ? (FaultCategory?)categorySelect.SelectedIndex : null;
        return RunAsync(async workspace =>
        {
            selectedWorkOrder = await workspace.Workshop.SaveWorkOrderAsync(request.Id, technicianId, priority,
                targetDate, diagnosisInput.Text, selectedWorkOrder?.Revision, category);
            ApplyWorkOrder();
            await ReloadRequestsAsync(workspace, request.TrackingNumber);
            SetMessage($"{request.TrackingNumber} iş emri kaydedildi.");
        });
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
        inventoryButton.Enabled = ready && !busy;
        reportButton.Enabled = ready && !busy;
        newDeviceButton.Enabled = CustomerId.HasValue;
        deviceSelect.Enabled = CustomerId.HasValue;
        editDeviceButton.Enabled = DeviceId.HasValue;
        deleteDeviceButton.Enabled = DeviceId.HasValue;
        captureConditionButton.Enabled = DeviceId.HasValue;
        captureConditionButton.Text = conditionDraft is null ? "Kabul bilgileri" : "Kabulü düzenle";
        viewConditionButton.Enabled = selectedRequest is not null;
        var status = selectedRequest?.Status;
        acceptanceReceiptButton.Enabled = selectedRequest is not null;
        deliveryReceiptButton.Enabled = status == ServiceStatus.Delivered;
        var hasClosureReason = selectedRequest?.History.LastOrDefault()?.ClosureReason is not null;
        closureButton.Enabled = hasClosureReason || (status is { } current && ServiceRequest.CanCloseTo(current, ServiceStatus.Cancelled));
        closureButton.Text = hasClosureReason ? "Kapanış notu" : "Kaydı kapat";
        var canPlan = status.HasValue && WorkOrder.CanPlan(status.Value);
        technicianSelect.Properties.ReadOnly = !canPlan;
        workPrioritySelect.Properties.ReadOnly = !canPlan;
        categorySelect.Properties.ReadOnly = !canPlan;
        targetDateInput.Properties.ReadOnly = !canPlan;
        diagnosisInput.Properties.ReadOnly = !canPlan;
        saveWorkOrderButton.Enabled = canPlan;
        quoteButton.Enabled = selectedWorkOrder is not null;
        workPartsButton.Enabled = selectedWorkOrder is not null;
        qualityButton.Enabled = status is ServiceStatus.Repaired or ServiceStatus.Delivered or ServiceStatus.Rework;
        deviceHistoryButton.Enabled = selectedRequest is not null;
        repairNoteInput.Properties.ReadOnly = status is not (ServiceStatus.UnderInspection or ServiceStatus.Rework);
        advanceButton.Enabled = status is ServiceStatus.Received or ServiceStatus.UnderInspection or ServiceStatus.Repaired or ServiceStatus.Rework;
        summaryButton.Enabled = selectedRequest is not null && !summarizing;
        advanceButton.Text = status switch
        {
            ServiceStatus.UnderInspection or ServiceStatus.Rework => "Onarımı tamamla",
            ServiceStatus.Repaired => "Teslim et",
            ServiceStatus.Delivered => "Teslim edildi",
            ServiceStatus.Cancelled or ServiceStatus.Unrepairable => StatusText(status.Value),
            _ => "İncelemeyi başlat"
        };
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
        ServiceStatus.Rework => "Yeniden onarım",
        ServiceStatus.Repaired => "Onarım tamamlandı",
        ServiceStatus.Delivered => "Teslim edildi",
        ServiceStatus.Cancelled => "İptal edildi",
        ServiceStatus.Unrepairable => "Onarılamaz",
        _ => status.ToString()
    };

    private sealed record DeviceOption(int Id, string DisplayName);
    private sealed record TechnicianOption(int Id, string DisplayName);
    private sealed record TicketRow(string TrackingNumber, string Customer, string Device, string Status, string Technician, string Priority);

    private static string PriorityText(WorkPriority? priority) => priority switch
    {
        WorkPriority.Normal => "Normal",
        WorkPriority.High => "Yüksek",
        WorkPriority.Urgent => "Acil",
        _ => "—"
    };
}
