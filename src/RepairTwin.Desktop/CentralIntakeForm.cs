using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using RepairTwin.ApiClient;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralIntakeForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly TextEdit originInput = new()
    {
        Dock = DockStyle.Fill, AccessibleName = "API adresi", Text = "http://127.0.0.1:"
    };
    private readonly SpinEdit companyInput = ScopeInput("Şirket numarası");
    private readonly SpinEdit branchInput = ScopeInput("Şube numarası");
    private readonly TextEdit staffInput = new() { Dock = DockStyle.Fill, AccessibleName = "Personel kimliği" };
    private readonly TextEdit secretInput = new() { Dock = DockStyle.Fill };
    private readonly bool demoToken;
    private readonly SimpleButton sessionButton = new() { Dock = DockStyle.Fill };
    private readonly LabelControl scopeLabel = Label("");
    private readonly TextEdit trackingInput = new() { Dock = DockStyle.Fill, AccessibleName = "Takip numarası" };
    private readonly SimpleButton findButton = new() { Dock = DockStyle.Fill, Text = "Kaydı getir" };
    private readonly SimpleButton inspectButton = new() { Dock = DockStyle.Fill, Text = "İncelemeye al" };
    private readonly SimpleButton acceptanceButton = new()
    {
        Name = "centralAcceptanceButton", Dock = DockStyle.Fill, Text = "Yeni kabul", AccessibleName = "Yeni merkezî servis kabulü"
    };
    private readonly SimpleButton queueButton = new() { Dock = DockStyle.Fill, Text = "İş kuyruğu" };
    private readonly SimpleButton assignedQueueButton = new() { Dock = DockStyle.Fill, Text = "Bana atananlar" };
    private readonly SimpleButton outcomeButton = new() { Dock = DockStyle.Fill, Text = "Kabul sonucunu bul" };
    private readonly SimpleButton workOrderButton = new() { Dock = DockStyle.Fill, Text = "İş emri" };
    private readonly SimpleButton completeRepairButton = new() { Dock = DockStyle.Fill, Text = "Onarımı tamamla" };
    private readonly SimpleButton qualityButton = new() { Dock = DockStyle.Fill, Text = "Kalite kontrol" };
    private readonly SimpleButton deliverButton = new() { Dock = DockStyle.Fill, Text = "Teslim et" };
    private readonly SimpleButton stockButton = new() { Dock = DockStyle.Fill, Text = "Depo stoku" };
    private readonly SimpleButton closeIntakeButton = new() { Dock = DockStyle.Fill, Text = "Kaydı kapat" };
    private readonly SimpleButton operationsButton = new() { Dock = DockStyle.Fill, Text = "Operasyon" };
    private readonly SimpleButton devicesButton = new() { Dock = DockStyle.Fill, Text = "Cihaz / müşteri" };
    private readonly SimpleButton trackingLinkButton = new() { Dock = DockStyle.Fill, Text = "Takip bağlantısı" };
    private readonly SimpleButton passwordButton = new() { Width = 130, Height = 24, Text = "Parolamı değiştir", Margin = new Padding(3, 1, 3, 1) };
    private readonly SimpleButton staffButton = new() { Width = 110, Height = 24, Text = "Personel", Margin = new Padding(3, 1, 3, 1) };
    private readonly LabelControl recordLabel = Label("Henüz kayıt yüklenmedi", bold: true);
    private readonly LabelControl message = Label("");
    private readonly MemoEdit fault = new() { Dock = DockStyle.Fill, AccessibleName = "Arıza açıklaması" };
    private readonly MemoEdit repairNote = new() { Dock = DockStyle.Fill, AccessibleName = "Son onarım notu" };
    private readonly LabelControl noteCaption = Label("Onarım notu", bold: true);
    private readonly ListBoxControl history = new() { Dock = DockStyle.Fill, AccessibleName = "Durum geçmişi" };
    private CentralIntakeClient? client;
    private CentralIntakeRecord? snapshot;
    private CancellationTokenSource? pending;
    private bool closingAfterSignOut;

    /// <param name="demoToken">
    /// <see langword="true"/> ise eski sentetik demo anahtarıyla bağlanılır (yalnızca API <c>--demo-tokens</c> ile açıldığında).
    /// Varsayılan giriş personel kimliği ve parolasıyladır (ADR-001, 2. dilim).
    /// </param>
    public CentralIntakeForm(bool demoToken = false)
    {
        this.demoToken = demoToken;
        Text = "RepairTwin AI · Merkezî servis pilotu";
        ClientSize = new Size(960, 630);
        MinimumSize = new Size(840, 550);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        secretInput.Properties.UseSystemPasswordChar = true;
        secretInput.AccessibleName = SecretCaption;
        staffInput.Visible = !demoToken;
        fault.Properties.ReadOnly = true;
        repairNote.Properties.ReadOnly = true;
        message.AccessibleName = "İşlem sonucu";
        scopeLabel.AccessibleName = "Oturum kapsamı";
        recordLabel.AccessibleName = "Kayıt özeti ve durum";

        Controls.Add(BuildLayout());
        sessionButton.Click += async (_, _) => await ToggleSessionAsync();
        secretInput.KeyDown += async (_, args) =>
        {
            if (args.KeyCode == Keys.Enter && client is null && sessionButton.Enabled)
            {
                args.SuppressKeyPress = true;
                await ToggleSessionAsync();
            }
        };
        findButton.Click += async (_, _) => await FindAsync();
        inspectButton.Click += async (_, _) => await InspectAsync();
        acceptanceButton.Click += async (_, _) => await OpenAcceptanceAsync();
        queueButton.Click += async (_, _) => await OpenQueueAsync(assignedOnly: false);
        assignedQueueButton.Click += async (_, _) => await OpenQueueAsync(assignedOnly: true);
        outcomeButton.Click += async (_, _) => await OpenOutcomeAsync();
        workOrderButton.Click += (_, _) => OpenWorkOrder();
        completeRepairButton.Click += async (_, _) => await CompleteRepairAsync();
        qualityButton.Click += async (_, _) => await OpenQualityAsync();
        deliverButton.Click += async (_, _) => await OpenDeliveryAsync();
        stockButton.Click += (_, _) => OpenInventory();
        closeIntakeButton.Click += async (_, _) => await OpenClosureAsync();
        operationsButton.Click += async (_, _) => await OpenOperationsAsync();
        devicesButton.Click += async (_, _) => await OpenDeviceDirectoryAsync();
        trackingLinkButton.Click += (_, _) => OpenTrackingLink();
        passwordButton.Click += (_, _) => OpenPasswordChange();
        staffButton.Click += (_, _) => OpenStaff();
        history.SelectedIndexChanged += (_, _) => ShowSelectedRepairNote();
        trackingInput.EditValueChanged += (_, _) =>
        {
            if (snapshot is not null)
            {
                ClearSnapshot();
                message.Text = "Takip numarası değişti. Yeni kaydı yükleyin.";
            }
        };
        trackingInput.KeyDown += async (_, args) =>
        {
            if (args.KeyCode == Keys.Enter && findButton.Enabled)
            {
                args.SuppressKeyPress = true;
                await FindAsync();
            }
        };
        message.Text = demoToken ? "API adresi ve sentetik demo anahtarıyla başlayın." : "API adresi, personel kimliği ve parolanızla oturum açın.";
        UpdateActions();
    }

    private Control BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(22, 16, 22, 18), ColumnCount = 1, RowCount = 6
        };
        foreach (var height in new[] { 36, 132, 67, 32, 42 })
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = Label("Merkezî servis kaydı", bold: true);
        title.Appearance.FontSizeDelta = 7;
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(outcomeButton, 1, 0);
        header.Controls.Add(workOrderButton, 2, 0);
        header.Controls.Add(assignedQueueButton, 3, 0);
        header.Controls.Add(completeRepairButton, 4, 0);
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(BuildSessionPanel(), 0, 1);

        var lookup = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 2, Margin = new Padding(0, 8, 0, 0) };
        lookup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        lookup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        lookup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        lookup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        lookup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        lookup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        lookup.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        lookup.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        lookup.Controls.Add(Label("Takip numarası"), 0, 0);
        lookup.Controls.Add(trackingInput, 0, 1);
        lookup.Controls.Add(findButton, 1, 1);
        lookup.Controls.Add(inspectButton, 2, 1);
        lookup.Controls.Add(acceptanceButton, 3, 1);
        lookup.Controls.Add(queueButton, 4, 1);
        lookup.Controls.Add(qualityButton, 5, 1);
        layout.Controls.Add(lookup, 0, 2);
        var recordActions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1, Margin = Padding.Empty };
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        recordActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        recordActions.Controls.Add(recordLabel, 0, 0);
        recordActions.Controls.Add(devicesButton, 1, 0);
        recordActions.Controls.Add(operationsButton, 2, 0);
        recordActions.Controls.Add(stockButton, 3, 0);
        recordActions.Controls.Add(deliverButton, 4, 0);
        recordActions.Controls.Add(closeIntakeButton, 5, 0);
        recordActions.Controls.Add(trackingLinkButton, 6, 0);
        layout.Controls.Add(recordActions, 0, 3);
        layout.Controls.Add(message, 0, 4);

        var details = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        details.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        details.Controls.Add(Label("Arıza açıklaması", bold: true), 0, 0);
        details.Controls.Add(Label("Durum geçmişi", bold: true), 1, 0);
        var notes = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        notes.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        notes.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        notes.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        notes.Controls.Add(fault, 0, 0);
        notes.Controls.Add(noteCaption, 0, 1);
        notes.Controls.Add(repairNote, 0, 2);
        details.Controls.Add(notes, 0, 1);
        details.Controls.Add(history, 1, 1);
        layout.Controls.Add(details, 0, 5);
        return layout;
    }

    private string SecretCaption => demoToken ? "Demo anahtarı" : "Parola";

    private Control BuildSessionPanel()
    {
        var group = new GroupControl { Dock = DockStyle.Fill, Text = "Yerel pilot oturumu" };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 3, Padding = new Padding(8, 3, 8, 4) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        layout.ColumnStyles.Add(demoToken ? new ColumnStyle(SizeType.Absolute, 0) : new ColumnStyle(SizeType.Percent, 30));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(Label("API adresi"), 0, 0);
        layout.Controls.Add(Label("Şirket"), 1, 0);
        layout.Controls.Add(Label("Şube"), 2, 0);
        layout.Controls.Add(Label(demoToken ? "" : "Personel kimliği"), 3, 0);
        layout.Controls.Add(Label(SecretCaption), 4, 0);
        layout.Controls.Add(originInput, 0, 1);
        layout.Controls.Add(companyInput, 1, 1);
        layout.Controls.Add(branchInput, 2, 1);
        layout.Controls.Add(staffInput, 3, 1);
        layout.Controls.Add(secretInput, 4, 1);
        layout.Controls.Add(sessionButton, 5, 1);
        layout.Controls.Add(scopeLabel, 0, 2);
        layout.SetColumnSpan(scopeLabel, 4);
        var accountActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty
        };
        accountActions.Controls.AddRange([staffButton, passwordButton]);
        layout.Controls.Add(accountActions, 4, 2);
        layout.SetColumnSpan(accountActions, 2);
        group.Controls.Add(layout);
        return group;
    }

    private async Task ToggleSessionAsync()
    {
        if (client is not null)
        {
            sessionButton.Enabled = false;
            var revoked = await SignOutQuietlyAsync();
            sessionButton.Enabled = true;
            ReleaseSession();
            ClearSnapshot();
            trackingInput.Text = "";
            message.Text = revoked
                ? "Oturum kapatıldı. Yeniden giriş yapabilirsiniz."
                : "Oturum bu bilgisayarda kapatıldı; sunucuya ulaşılamadığı için anahtar süresi dolunca geçersiz olur.";
            secretInput.Focus();
            return;
        }

        if (!Uri.TryCreate(originInput.Text.Trim(), UriKind.Absolute, out var origin))
        {
            message.Text = "Adres olarak http://127.0.0.1:port ya da ağdaki sunucu için https://sunucu-adı:port girin.";
            originInput.Focus();
            return;
        }

        var secret = secretInput.Text;
        secretInput.Text = "";
        sessionButton.Enabled = false;
        try
        {
            client = demoToken
                ? new CentralIntakeClient(origin, (int)companyInput.Value, (int)branchInput.Value, secret.Trim())
                : await CentralIntakeClient.SignInAsync(origin, (int)companyInput.Value, (int)branchInput.Value, staffInput.Text, secret);
            if (client is null)
            {
                // Sunucu, hesabın var olup olmadığını veya kilitli olduğunu ayırt etmeden yanıtlar.
                message.Text = "Personel kimliği veya parola hatalı. Art arda hatalı denemeler hesabı geçici olarak kilitler.";
                secretInput.Focus();
                return;
            }

            message.Text = demoToken
                ? "Oturum ayarlandı. Sunucu, yetkiyi kayıt isteğinde kontrol eder."
                : "Giriş yapıldı. Oturum yalnızca bu şube için geçerlidir.";
            trackingInput.Focus();
        }
        catch (ArgumentException)
        {
            message.Text = demoToken
                ? "API adresini, şirket ve şube numarasını ve demo anahtarını kontrol edin."
                : "API adresini, şirket ve şube numarasını, personel kimliğini ve parolayı kontrol edin.";
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            message.Text = "Bu API parola ile girişi desteklemiyor. PostgreSQL profiliyle başlatılan API’yi kullanın.";
        }
        catch (HttpRequestException error) when (error.InnerException is System.Security.Authentication.AuthenticationException)
        {
            message.Text = "Sunucunun güvenlik sertifikası doğrulanamadı. Sertifikanın bu bilgisayarda güvenilir olduğunu ve adresin sertifikadaki adla aynı olduğunu kontrol edin.";
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
        {
            message.Text = "API’ye ulaşılamadı veya geçersiz yanıt alındı. Adresi ve API’nin çalıştığını kontrol edin.";
        }
        finally
        {
            sessionButton.Enabled = true;
            UpdateActions();
        }
    }

    /// <summary>Parolayla açılmış oturumu sunucuda iptal etmeyi dener. Demo anahtarı için yapılacak bir şey yoktur.</summary>
    private async Task<bool> SignOutQuietlyAsync()
    {
        if (client is not { SessionExpiresAt: not null } session)
        {
            return true;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            await session.SignOutAsync(timeout.Token);
            return true;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || closingAfterSignOut || client?.SessionExpiresAt is null ||
            e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            return;
        }

        // Pencere kapanırken oturum sunucuda da kapatılır (ADR-001); sunucu yanıt vermezse kapanış en fazla 3 sn bekler.
        e.Cancel = true;
        closingAfterSignOut = true;
        await SignOutQuietlyAsync();
        ReleaseSession();
        Close();
    }

    private Task FindAsync()
    {
        var trackingNumber = trackingInput.Text.Trim();
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out _))
        {
            ClearSnapshot();
            message.Text = "RT-000001 biçiminde geçerli bir takip numarası girin.";
            return Task.CompletedTask;
        }

        return LoadAsync((session, token) => session.FindAsync(trackingNumber, token), "Kayıt yüklendi.");
    }

    private Task InspectAsync()
    {
        if (snapshot is not { Status: ServiceStatus.Received, VersionTag: { IsWeak: false } tag } record || tag.Tag == "*")
        {
            return Task.CompletedTask;
        }

        return LoadAsync(async (session, token) =>
        {
            await session.StartInspectionAsync(record, token);
            return await session.FindAsync(record.TrackingNumber, token);
        }, "Kayıt incelemeye alındı.");
    }

    private async Task OpenAcceptanceAsync()
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var dialog = new CentralAcceptanceForm(session, (int)companyInput.Value, (int)branchInput.Value);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.TrackingNumber is not { } trackingNumber ||
            !ReferenceEquals(client, session))
        {
            return;
        }

        trackingInput.Text = trackingNumber;
        await LoadAsync((active, token) => active.FindAsync(trackingNumber, token), "Kayıt yüklendi.", $"Kabul kaydedildi · {trackingNumber}.");
    }

    private async Task OpenQueueAsync(bool assignedOnly)
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var dialog = new CentralQueueForm(session, (int)companyInput.Value, (int)branchInput.Value, assignedOnly);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.TrackingNumber is { } trackingNumber && ReferenceEquals(client, session))
        {
            trackingInput.Text = trackingNumber;
            await FindAsync();
        }
    }

    private async Task OpenOperationsAsync()
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var dialog = new CentralOperationsForm(session, (int)companyInput.Value, (int)branchInput.Value);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.TrackingNumber is { } trackingNumber && ReferenceEquals(client, session))
        {
            trackingInput.Text = trackingNumber;
            await FindAsync();
        }
    }

    private async Task OpenDeviceDirectoryAsync()
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var dialog = new CentralDeviceDirectoryForm(session, (int)companyInput.Value, (int)branchInput.Value);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.TrackingNumber is { } trackingNumber && ReferenceEquals(client, session))
        {
            trackingInput.Text = trackingNumber;
            await FindAsync();
        }
    }

    private void OpenInventory()
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var dialog = new CentralWarehouseStockForm(session, (int)companyInput.Value, (int)branchInput.Value);
        dialog.ShowDialog(this);
    }

    private async Task OpenClosureAsync()
    {
        if (client is not { } session || pending is not null || snapshot is not { VersionTag: not null } record ||
            !ServiceRequest.CanCloseTo(record.Status, ServiceStatus.Cancelled))
        {
            return;
        }

        using var dialog = new ServiceClosureForm(record.TrackingNumber, ServiceRequest.CanCloseTo(record.Status, ServiceStatus.Unrepairable));
        if (dialog.ShowDialog(this) != DialogResult.OK || !ReferenceEquals(client, session))
        {
            return;
        }

        var recorded = false;
        await LoadAsync(async (active, token) =>
        {
            await active.CloseAsync(record, dialog.Outcome, dialog.Reason, token);
            recorded = true;
            return await active.FindAsync(record.TrackingNumber, token);
        }, "Kapanış kaydedildi. Açık parça rezervasyonları çözüldü.", recordedBeforeRefresh: () => recorded);
    }

    private async Task OpenOutcomeAsync()
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var dialog = new CentralAcceptanceOutcomeForm(session, (int)companyInput.Value, (int)branchInput.Value);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.TrackingNumber is { } trackingNumber && ReferenceEquals(client, session))
        {
            trackingInput.Text = trackingNumber;
            await LoadAsync((active, token) => active.FindAsync(trackingNumber, token), "Kayıt yüklendi.", $"Kabul kaydedildi · {trackingNumber}.");
        }
    }

    private void OpenWorkOrder()
    {
        if (client is { } session && pending is null && snapshot is { VersionTag: not null } record)
        {
            using var dialog = new CentralWorkOrderForm(session, record.TrackingNumber, (int)companyInput.Value, (int)branchInput.Value,
                WorkOrder.CanPlan(record.Status));
            dialog.ShowDialog(this);
        }
    }

    private async Task CompleteRepairAsync()
    {
        if (client is not { } session || pending is not null ||
            snapshot is not { Status: ServiceStatus.UnderInspection or ServiceStatus.Rework, VersionTag: not null } record)
        {
            return;
        }

        using var dialog = new CentralRepairForm(record.TrackingNumber);
        if (dialog.ShowDialog(this) != DialogResult.OK || !ReferenceEquals(client, session))
        {
            return;
        }

        await LoadAsync(async (active, token) =>
        {
            await active.CompleteRepairAsync(record, dialog.RepairNote, token);
            return await active.FindAsync(record.TrackingNumber, token);
        }, "Onarım tamamlandı.");
    }

    private void OpenPasswordChange()
    {
        if (client is { SessionExpiresAt: not null } session && pending is null)
        {
            using var dialog = new CentralPasswordForm(session);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                message.Text = "Parolanız değiştirildi. Diğer cihazlardaki oturumlarınız kapatıldı.";
            }
        }
    }

    private void OpenStaff()
    {
        if (client is { } session && pending is null)
        {
            using var dialog = new CentralStaffForm(session);
            dialog.ShowDialog(this);
        }
    }

    private void OpenTrackingLink()
    {
        if (client is { } session && pending is null && snapshot is { } record)
        {
            using var dialog = new CentralTrackingLinkForm(session, record.TrackingNumber);
            dialog.ShowDialog(this);
        }
    }

    private async Task OpenQualityAsync()
    {
        if (client is { } session && pending is null && snapshot is { } record && CanOpenQuality(record))
        {
            using var dialog = new CentralQualityForm(session, record);
            if (dialog.ShowDialog(this) == DialogResult.Retry && ReferenceEquals(client, session))
            {
                await LoadAsync((active, token) => active.FindAsync(record.TrackingNumber, token), "Kayıt yüklendi.",
                    $"Atölyeye dönüş kaydedildi · {record.TrackingNumber}.");
            }
        }
    }

    private async Task OpenDeliveryAsync()
    {
        if (client is not { } session || pending is not null || snapshot is not { Status: ServiceStatus.Repaired, VersionTag: not null } record)
        {
            return;
        }

        using var dialog = new CentralDeliveryForm(session, record);
        if (dialog.ShowDialog(this) == DialogResult.OK && ReferenceEquals(client, session))
        {
            await LoadAsync((active, token) => active.FindAsync(record.TrackingNumber, token), "Kayıt yüklendi.",
                $"Teslim kaydedildi · {record.TrackingNumber}.");
        }
    }

    private async Task LoadAsync(Func<CentralIntakeClient, CancellationToken, Task<CentralIntakeRecord>> load, string successMessage,
        string? confirmation = null, Func<bool>? recordedBeforeRefresh = null)
    {
        if (client is not { } session || pending is not null)
        {
            return;
        }

        using var operation = new CancellationTokenSource();
        pending = operation;
        ClearSnapshot();
        SetMessage("Sunucudan yanıt bekleniyor…");
        try
        {
            var record = await load(session, operation.Token);
            if (IsCurrent(operation))
            {
                ShowRecord(record);
                SetMessage(record.Status == ServiceStatus.Received && record.VersionTag is null
                    ? "Kayıt sürümü alınamadı. İnceleme için PostgreSQL pilot API’sini kullanın."
                    : successMessage);
            }
        }
        catch (HttpRequestException error) when (IsCurrent(operation))
        {
            SetError(error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum sona erdi veya reddedildi. Oturumu kapatıp yeniden giriş yapın.",
                HttpStatusCode.Forbidden => "Bu işlem için yetkiniz veya geçerli atamanız yok.",
                HttpStatusCode.NotFound => "Bu şubede belirtilen takip numarası bulunamadı.",
                HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict =>
                    "Kayıt değişti veya seçilen işlem mevcut durumda yapılamıyor. Güncel kaydı yeniden yükleyin.",
                HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout =>
                    "Sunucu yanıtı zaman aşımına uğradı. Kaydı yeniden yükleyin.",
                _ => "Sunucu işlemi tamamlanamadı. Bağlantıyı kontrol edip kaydı yeniden yükleyin."
            });
        }
        catch (OperationCanceledException) when (IsCurrent(operation))
        {
            SetError("Sunucu yanıtı zaman aşımına uğradı. Kaydı yeniden yükleyin.");
        }
        catch (Exception error) when (IsCurrent(operation) && IsResponseError(error))
        {
            SetError("Sunucudan geçerli kayıt veya sürüm bilgisi alınamadı. Kaydı yeniden yükleyin.");
        }
        catch (Exception error) when (!IsCurrent(operation) &&
            (error is HttpRequestException or OperationCanceledException || IsResponseError(error)))
        {
            // A closed session can no longer change this form or a replacement session.
        }
        finally
        {
            if (IsCurrent(operation))
            {
                pending = null;
                UpdateActions();
            }
        }

        void SetMessage(string text) => message.Text = confirmation is null ? text : $"{confirmation} {text}";

        void SetError(string text) => SetMessage(recordedBeforeRefresh?.Invoke() == true
            ? $"{successMessage} Güncel detay yüklenemedi. Kaydı yeniden sorgulayın."
            : text);
    }

    private bool IsCurrent(CancellationTokenSource operation) => ReferenceEquals(pending, operation);

    private static bool IsResponseError(Exception error) =>
        error is InvalidOperationException or JsonException or ArgumentException or IOException or NotSupportedException or FormatException;

    private void ShowRecord(CentralIntakeRecord record)
    {
        snapshot = record;
        recordLabel.Text = $"{record.TrackingNumber}  ·  Cihaz #{record.DeviceId}  ·  {StatusLabel(record.Status)}";
        fault.Text = record.FaultDescription;
        foreach (var entry in record.History)
        {
            history.Items.Add($"{entry.ChangedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Turkish)}  ·  {StatusLabel(entry.Status)}");
        }
        ShowSelectedRepairNote();
    }

    private void ShowSelectedRepairNote()
    {
        if (snapshot is not { } record)
        {
            noteCaption.Text = "Onarım notu";
            repairNote.AccessibleName = noteCaption.Text;
            repairNote.Text = "";
            return;
        }

        var index = history.SelectedIndex;
        var selected = index >= 0 && index < record.History.Count ? record.History[index] : null;
        var reason = selected?.ClosureReason;
        if (selected?.RepairNote is null && reason is null)
        {
            reason = record.History.LastOrDefault()?.ClosureReason;
        }
        noteCaption.Text = reason is not null ? "Kapanış gerekçesi" : "Onarım notu";
        repairNote.AccessibleName = noteCaption.Text;
        repairNote.Text = reason ?? selected?.RepairNote ?? record.History.LastOrDefault(item => item.RepairNote is not null)?.RepairNote ?? "";
    }

    private void ClearSnapshot()
    {
        snapshot = null;
        recordLabel.Text = "Henüz kayıt yüklenmedi";
        fault.Text = "";
        ShowSelectedRepairNote();
        history.Items.Clear();
        UpdateActions();
    }

    private void UpdateActions()
    {
        var connected = client is not null;
        originInput.Properties.ReadOnly = connected;
        companyInput.Enabled = !connected;
        branchInput.Enabled = !connected;
        staffInput.Enabled = !connected;
        secretInput.Enabled = !connected;
        sessionButton.Text = connected ? "Oturumu kapat" : "Oturum aç";
        scopeLabel.Text = client switch
        {
            null => "Oturum kapalı",
            { SessionExpiresAt: { } expires } =>
                $"Oturum kapsamı  ·  Şirket {companyInput.Value:0}  ·  Şube {branchInput.Value:0}  ·  {staffInput.Text.Trim()}  ·  Bitiş {expires.ToLocalTime():HH:mm}",
            _ => $"Oturum kapsamı  ·  Şirket {companyInput.Value:0}  ·  Şube {branchInput.Value:0}"
        };
        var available = connected && pending is null;
        trackingInput.Enabled = available;
        findButton.Enabled = available;
        acceptanceButton.Enabled = available;
        queueButton.Enabled = available;
        assignedQueueButton.Enabled = available;
        stockButton.Enabled = available;
        operationsButton.Enabled = available;
        devicesButton.Enabled = available;
        outcomeButton.Enabled = available;
        workOrderButton.Enabled = available && snapshot?.VersionTag is not null;
        trackingLinkButton.Enabled = available && snapshot is not null;
        passwordButton.Visible = staffButton.Visible = !demoToken;
        passwordButton.Enabled = available && client?.SessionExpiresAt is not null;
        staffButton.Enabled = available;
        completeRepairButton.Enabled = available && snapshot is { Status: ServiceStatus.UnderInspection or ServiceStatus.Rework, VersionTag: not null };
        qualityButton.Enabled = available && snapshot is { } qualityRecord && CanOpenQuality(qualityRecord);
        deliverButton.Enabled = available && snapshot is { Status: ServiceStatus.Repaired, VersionTag: not null };
        closeIntakeButton.Enabled = available && snapshot is { VersionTag: not null } record &&
            ServiceRequest.CanCloseTo(record.Status, ServiceStatus.Cancelled);
        inspectButton.Enabled = available && snapshot is { Status: ServiceStatus.Received, VersionTag: { IsWeak: false } tag } && tag.Tag != "*";
    }

    private static bool CanOpenQuality(CentralIntakeRecord record) =>
        record.VersionTag is not null && record.History.Any(item => item.Status == ServiceStatus.Repaired);

    private void ReleaseSession()
    {
        var operation = pending;
        var previousClient = client;
        pending = null;
        client = null;
        operation?.Cancel();
        previousClient?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseSession();
        }
        base.Dispose(disposing);
    }

    private static SpinEdit ScopeInput(string name)
    {
        var input = new SpinEdit { Dock = DockStyle.Fill, AccessibleName = name };
        input.Properties.IsFloatValue = false;
        input.Properties.MinValue = 1;
        input.Properties.MaxValue = int.MaxValue;
        input.Value = 1;
        return input;
    }

    private static LabelControl Label(string text, bool bold = false)
    {
        var label = new LabelControl { Dock = DockStyle.Fill, Text = text, AutoSizeMode = LabelAutoSizeMode.None };
        if (bold)
        {
            label.Appearance.FontStyleDelta = FontStyle.Bold;
        }
        return label;
    }

    internal static string StatusLabel(ServiceStatus status) => status switch
    {
        ServiceStatus.Received => "Alındı",
        ServiceStatus.UnderInspection => "İnceleniyor",
        ServiceStatus.Repaired => "Onarıldı",
        ServiceStatus.Delivered => "Teslim edildi",
        ServiceStatus.Rework => "Yeniden onarım",
        ServiceStatus.Cancelled => "İptal",
        ServiceStatus.Unrepairable => "Onarılamadı",
        _ => "Bilinmeyen durum"
    };
}
