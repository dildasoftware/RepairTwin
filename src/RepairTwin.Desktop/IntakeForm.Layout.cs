using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraTab;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed partial class IntakeForm
{
    private static readonly Color Canvas = Color.FromArgb(241, 245, 248);
    private static readonly Color Ink = Color.FromArgb(21, 41, 53);
    private static readonly Color MutedInk = Color.FromArgb(76, 98, 111);
    private static readonly Color Accent = Color.FromArgb(0, 111, 101);

    private readonly TableLayoutPanel workspaceLayout = new();
    private readonly GridControl requestGrid = new();
    private readonly GridView requestView = new();
    private readonly LabelControl recordCount = Label(string.Empty, 10, MutedInk);
    private readonly LabelControl openTotal = Label("0", 19, Ink, bold: true);
    private readonly LabelControl lateTotal = Label("0", 19, Color.FromArgb(153, 38, 49), bold: true);
    private readonly LabelControl deliveredTotal = Label("0", 19, Accent, bold: true);
    private readonly ComboBoxEdit queueFilter = Choice("İş listesi filtresi", "Tümü", "Açık işler", "Geciken onarımlar", "Teslim edilenler");
    private readonly LabelControl emptyList = Label("Bu görünümde servis kaydı yok.", 11, MutedInk);
    private readonly LabelControl message = Label(string.Empty, 10, Accent);
    private readonly TextEdit searchInput = new() { AccessibleName = "Takip numarası" };
    private readonly SimpleButton searchButton = Button("Bul");
    private readonly XtraTabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly XtraTabPage newRequestPage = new() { Text = "Yeni kayıt" };
    private readonly XtraTabPage detailsPage = new() { Text = "Kayıt detayı" };
    private readonly XtraTabPage workshopPage = new() { Text = "İş emri" };
    private readonly LabelControl workOrderNumber = Label("Servis kaydı seçin", 17, Ink, bold: true);
    private readonly LookUpEdit technicianSelect = Lookup("Teknisyen", nameof(TechnicianOption.DisplayName), nameof(TechnicianOption.Id));
    private readonly ComboBoxEdit workPrioritySelect = Choice("Öncelik", "Normal", "Yüksek", "Acil");
    private readonly ComboBoxEdit categorySelect = Choice("Arıza kategorisi",
        [WorkshopReportForm.CategoryText(null), .. Enum.GetValues<FaultCategory>().Select(category => WorkshopReportForm.CategoryText(category))]);
    private readonly DateEdit targetDateInput = new() { AccessibleName = "Hedef onarım tarihi", Dock = DockStyle.Fill };
    private readonly MemoEdit diagnosisInput = new() { AccessibleName = "Teşhis notu", Dock = DockStyle.Fill };
    private readonly SimpleButton newTechnicianButton = Button("Teknisyen ekle");
    private readonly SimpleButton saveWorkOrderButton = Button("İş emrini kaydet", primary: true);
    private readonly SimpleButton quoteButton = Button("Teklifler");
    private readonly SimpleButton workPartsButton = Button("Parçalar");
    private readonly SimpleButton inventoryButton = Button("Parça stoku");
    private readonly SimpleButton reportButton = Button("Raporlar");
    private readonly SimpleButton qualityButton = Button("Kalite kontrol");
    private readonly SimpleButton deviceHistoryButton = Button("Cihaz geçmişi");
    private readonly LookUpEdit customerSelect = Lookup("Müşteri", nameof(Customer.Name), nameof(Customer.Id));
    private readonly LookUpEdit deviceSelect = Lookup("Cihaz", nameof(DeviceOption.DisplayName), nameof(DeviceOption.Id));
    private readonly SimpleButton newCustomerButton = Button("Müşteri ekle");
    private readonly SimpleButton newDeviceButton = Button("Cihaz ekle");
    private readonly SimpleButton editDeviceButton = Button("Cihazı düzenle");
    private readonly SimpleButton deleteDeviceButton = Button("Cihazı sil");
    private readonly MemoEdit faultInput = new() { AccessibleName = "Arıza açıklaması" };
    private readonly SimpleButton openButton = Button("Servis kaydı aç", primary: true);
    private readonly SimpleButton captureConditionButton = Button("Kabul bilgileri");
    private readonly SimpleButton viewConditionButton = Button("Kabul bilgileri");
    private readonly LabelControl detailNumber = Label("Kayıt seçin", 19, Ink, bold: true);
    private readonly LabelControl detailStatus = Label(string.Empty, 11, Accent, bold: true);
    private readonly LabelControl detailReceived = Label(string.Empty, 10, MutedInk);
    private readonly MemoEdit detailFault = new() { AccessibleName = "Kayıt arıza açıklaması" };
    private readonly MemoEdit repairNoteInput = new() { AccessibleName = "Onarım notu", Dock = DockStyle.Fill };
    private readonly ListBoxControl historyList = new() { AccessibleName = "Durum geçmişi" };
    private readonly SimpleButton advanceButton = Button("İncelemeyi başlat", primary: true);
    private readonly SimpleButton summaryButton = Button("AI özeti");
    private readonly SimpleButton acceptanceReceiptButton = Button("Kabul fişi PDF");
    private readonly SimpleButton deliveryReceiptButton = Button("Teslim fişi PDF");
    private readonly SimpleButton closureButton = Button("Kaydı kapat");

    private void BuildLayout()
    {
        Text = "RepairTwin AI";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10F);
        MinimumSize = new Size(1150, 735);
        ClientSize = new Size(1200, 735);
        Load += (_, _) => FitToScreen();

        var root = Column(Canvas, new Padding(24, 16, 24, 10), 98, -1, 34);
        var heading = Column(Canvas, Padding.Empty, 26, 60);
        heading.Controls.Add(Label("RepairTwin AI", 10, Accent, bold: true), 0, 0);
        heading.Controls.Add(Label("Atölye yönetimi", 24, Ink, bold: true), 0, 1);
        var header = FieldAndButton(FieldAndButton(heading, inventoryButton, 122), reportButton, 102);
        foreach (var button in new[] { inventoryButton, reportButton })
        {
            button.Dock = DockStyle.None;
            button.Anchor = AnchorStyles.Right;
            button.Size = new Size(button == inventoryButton ? 112 : 92, 34);
        }
        root.Controls.Add(header, 0, 0);

        workspaceLayout.Dock = DockStyle.Fill;
        workspaceLayout.Margin = Padding.Empty;
        workspaceLayout.ColumnCount = 2;
        workspaceLayout.RowCount = 1;
        workspaceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        workspaceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        workspaceLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspaceLayout.Controls.Add(BuildRequestList(), 0, 0);
        workspaceLayout.Controls.Add(BuildEditor(), 1, 0);
        root.Controls.Add(workspaceLayout, 0, 1);
        root.Controls.Add(message, 0, 2);
        Controls.Add(root);
    }

    private TableLayoutPanel BuildRequestList()
    {
        var card = Column(Color.White, new Padding(16, 12, 16, 16), 40, 78, 43, -1);
        card.Margin = new Padding(0, 0, 10, 0);
        var title = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        title.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        title.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        recordCount.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        title.Controls.Add(Label("Servis iş listesi", 15, Ink, bold: true), 0, 0);
        title.Controls.Add(recordCount, 1, 0);
        card.Controls.Add(title, 0, 0);

        var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 8) };
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var index = 0; index < 3; index++)
        {
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        }
        metrics.Controls.Add(Metric("Açık işler", openTotal), 0, 0);
        metrics.Controls.Add(Metric("Geciken onarımlar", lateTotal), 1, 0);
        metrics.Controls.Add(Metric("Teslim edilen", deliveredTotal), 2, 0);
        card.Controls.Add(metrics, 0, 1);

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.Controls.Add(queueFilter, 0, 0);
        searchInput.Properties.NullValuePrompt = "Takip numarası · RT-000001";
        searchInput.Properties.MaxLength = 24;
        toolbar.Controls.Add(FieldAndButton(searchInput, searchButton, 78), 1, 0);
        card.Controls.Add(toolbar, 0, 2);

        requestGrid.Dock = DockStyle.Fill;
        requestGrid.AccessibleName = "Servis kayıtları";
        requestGrid.MainView = requestView;
        requestGrid.ViewCollection.Add(requestView);
        requestView.OptionsBehavior.Editable = false;
        requestView.OptionsSelection.EnableAppearanceFocusedCell = false;
        requestView.OptionsView.ShowGroupPanel = false;
        requestView.OptionsView.ShowIndicator = false;
        requestView.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
        requestView.RowHeight = 37;
        requestView.ColumnPanelRowHeight = 36;
        requestView.Appearance.Row.Font = Font;
        requestView.Appearance.HeaderPanel.Font = new Font(Font, FontStyle.Bold);
        GridColumn(nameof(TicketRow.TrackingNumber), "Takip no", 96);
        GridColumn(nameof(TicketRow.Customer), "Müşteri", 111);
        GridColumn(nameof(TicketRow.Device), "Cihaz", 101);
        GridColumn(nameof(TicketRow.Status), "Durum", 112);
        GridColumn(nameof(TicketRow.Technician), "Teknisyen", 115);
        GridColumn(nameof(TicketRow.Priority), "Öncelik", 74);

        emptyList.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        var list = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
        list.Controls.Add(requestGrid);
        list.Controls.Add(emptyList);
        emptyList.BringToFront();
        card.Controls.Add(list, 0, 3);
        return card;
    }

    private Control BuildEditor()
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(10, 0, 0, 0),
            Padding = new Padding(8)
        };
        card.Controls.Add(tabs);
        tabs.TabPages.AddRange([newRequestPage, detailsPage, workshopPage]);

        faultInput.Dock = DockStyle.Fill;
        faultInput.Properties.MaxLength = ServiceRequest.DescriptionLimit;
        faultInput.Properties.NullValuePrompt = "Cihazdaki sorunu yazın";
        var form = Column(Color.White, new Padding(14, 10, 14, 14), 25, 37, 25, 37, 36, 25, -1, 48);
        form.Controls.Add(Label("Müşteri", 10, Ink, bold: true), 0, 0);
        form.Controls.Add(FieldAndButton(customerSelect, newCustomerButton, 106), 0, 1);
        form.Controls.Add(Label("Cihaz", 10, Ink, bold: true), 0, 2);
        form.Controls.Add(FieldAndButton(deviceSelect, newDeviceButton, 106), 0, 3);
        var deviceActions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
        deviceActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        deviceActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        deviceActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editDeviceButton.Margin = new Padding(0, 3, 7, 4);
        deviceActions.Controls.Add(editDeviceButton, 0, 0);
        deviceActions.Controls.Add(deleteDeviceButton, 1, 0);
        form.Controls.Add(deviceActions, 0, 4);
        form.Controls.Add(Label("Arıza açıklaması", 10, Ink, bold: true), 0, 5);
        form.Controls.Add(faultInput, 0, 6);
        form.Controls.Add(FieldAndButton(openButton, captureConditionButton, 132), 0, 7);
        newRequestPage.Controls.Add(form);

        detailFault.Dock = DockStyle.Fill;
        detailFault.Properties.ReadOnly = true;
        repairNoteInput.Properties.MaxLength = ServiceRequest.RepairNoteLimit;
        repairNoteInput.Properties.NullValuePrompt = "Yapılan işlemi yazın";
        historyList.Dock = DockStyle.Fill;
        var details = Column(Color.White, new Padding(14, 10, 14, 14), 37, 25, 24, 24, 69, 25, 68, 34, -1, 48, 36);
        details.Controls.Add(FieldAndButton(detailNumber, deviceHistoryButton, 116), 0, 0);
        details.Controls.Add(detailStatus, 0, 1);
        details.Controls.Add(detailReceived, 0, 2);
        details.Controls.Add(Label("Arıza açıklaması", 10, Ink, bold: true), 0, 3);
        details.Controls.Add(detailFault, 0, 4);
        details.Controls.Add(Label("Onarım notu", 10, Ink, bold: true), 0, 5);
        details.Controls.Add(repairNoteInput, 0, 6);
        details.Controls.Add(FieldAndButton(Label("Durum geçmişi", 10, Ink, bold: true), viewConditionButton, 112), 0, 7);
        details.Controls.Add(historyList, 0, 8);
        details.Controls.Add(FieldAndButton(FieldAndButton(advanceButton, summaryButton, 75), qualityButton, 100), 0, 9);
        details.Controls.Add(FieldAndButton(FieldAndButton(acceptanceReceiptButton, deliveryReceiptButton, 115), closureButton, 96), 0, 10);
        detailsPage.Controls.Add(details);
        workshopPage.Controls.Add(BuildWorkshop());
        return card;
    }

    private Control BuildWorkshop()
    {
        targetDateInput.Properties.AllowNullInput = DefaultBoolean.True;
        targetDateInput.Properties.NullText = "Hedef tarih seçin";
        diagnosisInput.Properties.MaxLength = WorkOrder.DiagnosisLimit;
        diagnosisInput.Properties.NullValuePrompt = "İnceleme bulgusunu ve yapılacak işlemi yazın";
        var form = Column(Color.White, new Padding(14, 10, 14, 14), 42, 28, 37, 28, 37, 28, 37, 28, 37, 28, -1, 48);
        form.Controls.Add(workOrderNumber, 0, 0);
        form.Controls.Add(Label("Sorumlu teknisyen", 10, Ink, bold: true), 0, 1);
        form.Controls.Add(FieldAndButton(technicianSelect, newTechnicianButton, 110), 0, 2);
        form.Controls.Add(Label("Öncelik", 10, Ink, bold: true), 0, 3);
        form.Controls.Add(workPrioritySelect, 0, 4);
        form.Controls.Add(Label("Hedef onarım tarihi (isteğe bağlı)", 10, Ink, bold: true), 0, 5);
        form.Controls.Add(targetDateInput, 0, 6);
        form.Controls.Add(Label("Arıza kategorisi (isteğe bağlı)", 10, Ink, bold: true), 0, 7);
        form.Controls.Add(categorySelect, 0, 8);
        form.Controls.Add(Label("Teşhis notu", 10, Ink, bold: true), 0, 9);
        form.Controls.Add(diagnosisInput, 0, 10);
        form.Controls.Add(FieldAndButton(FieldAndButton(saveWorkOrderButton, quoteButton, 82), workPartsButton, 84), 0, 11);
        return form;
    }

    /// <summary>
    /// Küçük çözünürlüklü ekranda (ör. 1366x768 projeksiyon) en küçük pencere boyutu ekrandan taşmasın;
    /// pencere çalışma alanına sığmıyorsa ekranı kaplayacak şekilde açılır.
    /// </summary>
    private void FitToScreen()
    {
        var area = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
        if (Width > area.Width || Height > area.Height)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private static Control Metric(string title, LabelControl value)
    {
        var panel = Column(Canvas, new Padding(9, 2, 9, 2), 26, -1);
        panel.Margin = new Padding(0, 0, 6, 0);
        value.Margin = Padding.Empty;
        value.Appearance.TextOptions.VAlignment = VertAlignment.Top;
        panel.Controls.Add(Label(title, 9, MutedInk), 0, 0);
        panel.Controls.Add(value, 0, 1);
        return panel;
    }

    private static ComboBoxEdit Choice(string name, params string[] values)
    {
        var choice = new ComboBoxEdit { AccessibleName = name, Dock = DockStyle.Fill };
        choice.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        choice.Properties.Items.AddRange(values);
        choice.SelectedIndex = 0;
        return choice;
    }

    private void GridColumn(string fieldName, string caption, int width)
    {
        var column = requestView.Columns.AddVisible(fieldName, caption);
        column.MinWidth = width - 18;
        column.Width = width;
    }

    private static TableLayoutPanel Column(Color background, Padding padding, params int[] heights)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = background, Padding = padding, Margin = Padding.Empty,
            ColumnCount = 1, RowCount = heights.Length
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in heights)
        {
            panel.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }

        return panel;
    }

    private static TableLayoutPanel FieldAndButton(Control field, SimpleButton button, int buttonWidth)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, buttonWidth));
        field.Dock = DockStyle.Fill;
        field.Margin = new Padding(0, 3, 7, 3);
        row.Controls.Add(field, 0, 0);
        row.Controls.Add(button, 1, 0);
        return row;
    }

    private static LabelControl Label(string text, float size, Color color, bool bold = false)
    {
        var label = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Text = text };
        label.Appearance.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        label.Appearance.ForeColor = color;
        label.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        return label;
    }

    private static SimpleButton Button(string text, bool primary = false)
    {
        var button = new SimpleButton { Text = text, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 4) };
        if (primary)
        {
            button.Appearance.BackColor = Accent;
            button.Appearance.ForeColor = Color.White;
            button.Appearance.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        }

        return button;
    }

    private static LookUpEdit Lookup(string label, string displayMember, string valueMember)
    {
        var lookup = new LookUpEdit { AccessibleName = label };
        lookup.Properties.DisplayMember = displayMember;
        lookup.Properties.ValueMember = valueMember;
        lookup.Properties.NullText = $"{label} seçin";
        lookup.Properties.ShowHeader = false;
        lookup.Properties.ShowFooter = false;
        lookup.Properties.Columns.Add(new LookUpColumnInfo(displayMember));
        return lookup;
    }
}
