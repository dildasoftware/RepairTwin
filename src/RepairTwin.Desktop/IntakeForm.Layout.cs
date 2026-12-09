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
    private readonly LabelControl emptyList = Label("Henüz servis kaydı yok.", 11, MutedInk);
    private readonly LabelControl message = Label(string.Empty, 10, Accent);
    private readonly TextEdit searchInput = new() { AccessibleName = "Takip numarası" };
    private readonly SimpleButton searchButton = Button("Bul");
    private readonly XtraTabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly XtraTabPage newRequestPage = new() { Text = "Yeni kayıt" };
    private readonly XtraTabPage detailsPage = new() { Text = "Kayıt detayı" };
    private readonly LookUpEdit customerSelect = Lookup("Müşteri", nameof(Customer.Name), nameof(Customer.Id));
    private readonly LookUpEdit deviceSelect = Lookup("Cihaz", nameof(DeviceOption.DisplayName), nameof(DeviceOption.Id));
    private readonly SimpleButton newCustomerButton = Button("Müşteri ekle");
    private readonly SimpleButton newDeviceButton = Button("Cihaz ekle");
    private readonly SimpleButton editDeviceButton = Button("Cihazı düzenle");
    private readonly SimpleButton deleteDeviceButton = Button("Cihazı sil");
    private readonly MemoEdit faultInput = new() { AccessibleName = "Arıza açıklaması" };
    private readonly SimpleButton openButton = Button("Servis kaydı aç", primary: true);
    private readonly LabelControl detailNumber = Label("Kayıt seçin", 19, Ink, bold: true);
    private readonly LabelControl detailStatus = Label(string.Empty, 11, Accent, bold: true);
    private readonly LabelControl detailReceived = Label(string.Empty, 10, MutedInk);
    private readonly MemoEdit detailFault = new() { AccessibleName = "Kayıt arıza açıklaması" };
    private readonly MemoEdit repairNoteInput = new() { AccessibleName = "Onarım notu", Dock = DockStyle.Fill };
    private readonly ListBoxControl historyList = new() { AccessibleName = "Durum geçmişi" };
    private readonly SimpleButton advanceButton = Button("İncelemeyi başlat", primary: true);
    private readonly SimpleButton summaryButton = Button("AI özeti");

    private void BuildLayout()
    {
        Text = "RepairTwin AI";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10F);
        MinimumSize = new Size(1000, 665);
        ClientSize = new Size(1200, 735);

        var root = Column(Canvas, new Padding(24, 16, 24, 10), 68, -1, 34);
        var heading = Column(Canvas, Padding.Empty, 23, 42);
        heading.Controls.Add(Label("RepairTwin AI", 10, Accent, bold: true), 0, 0);
        heading.Controls.Add(Label("Servis kabulü", 24, Ink, bold: true), 0, 1);
        root.Controls.Add(heading, 0, 0);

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
        var card = Column(Color.White, new Padding(16, 12, 16, 16), 34, 43, -1);
        card.Margin = new Padding(0, 0, 10, 0);
        var title = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        title.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        title.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        recordCount.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        title.Controls.Add(Label("Servis kayıtları", 15, Ink, bold: true), 0, 0);
        title.Controls.Add(recordCount, 1, 0);
        card.Controls.Add(title, 0, 0);

        searchInput.Properties.NullValuePrompt = "Takip numarası · RT-000001";
        searchInput.Properties.MaxLength = 24;
        card.Controls.Add(FieldAndButton(searchInput, searchButton, 78), 0, 1);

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
        GridColumn(nameof(TicketRow.Customer), "Müşteri", 127);
        GridColumn(nameof(TicketRow.Device), "Cihaz", 120);
        GridColumn(nameof(TicketRow.Status), "Durum", 96);
        GridColumn(nameof(TicketRow.Received), "Kabul zamanı", 128);

        emptyList.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        var list = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
        list.Controls.Add(requestGrid);
        list.Controls.Add(emptyList);
        emptyList.BringToFront();
        card.Controls.Add(list, 0, 2);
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
        tabs.TabPages.AddRange([newRequestPage, detailsPage]);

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
        form.Controls.Add(openButton, 0, 7);
        newRequestPage.Controls.Add(form);

        detailFault.Dock = DockStyle.Fill;
        detailFault.Properties.ReadOnly = true;
        repairNoteInput.Properties.MaxLength = ServiceRequest.RepairNoteLimit;
        repairNoteInput.Properties.NullValuePrompt = "Yapılan işlemi yazın";
        historyList.Dock = DockStyle.Fill;
        var details = Column(Color.White, new Padding(14, 10, 14, 14), 37, 25, 24, 24, 69, 25, 68, 25, -1, 48);
        details.Controls.Add(detailNumber, 0, 0);
        details.Controls.Add(detailStatus, 0, 1);
        details.Controls.Add(detailReceived, 0, 2);
        details.Controls.Add(Label("Arıza açıklaması", 10, Ink, bold: true), 0, 3);
        details.Controls.Add(detailFault, 0, 4);
        details.Controls.Add(Label("Onarım notu", 10, Ink, bold: true), 0, 5);
        details.Controls.Add(repairNoteInput, 0, 6);
        details.Controls.Add(Label("Durum geçmişi", 10, Ink, bold: true), 0, 7);
        details.Controls.Add(historyList, 0, 8);
        details.Controls.Add(FieldAndButton(advanceButton, summaryButton, 95), 0, 9);
        detailsPage.Controls.Add(details);
        return card;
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
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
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
