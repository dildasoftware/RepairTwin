using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class QuoteLineDialog : XtraForm
{
    private readonly ComboBoxEdit kind = new() { Dock = DockStyle.Fill, AccessibleName = "Kalem türü" };
    private readonly TextEdit description = new() { Dock = DockStyle.Fill, AccessibleName = "Kalem açıklaması" };
    private readonly SpinEdit quantity = new() { Dock = DockStyle.Fill, AccessibleName = "Adet" };
    private readonly SpinEdit unitPrice = new() { Dock = DockStyle.Fill, AccessibleName = "Birim fiyat (TL)" };

    public QuoteLineDialog(QuoteLineInput? existing = null)
    {
        Text = existing is null ? "Teklif kalemi ekle" : "Teklif kalemini düzenle";
        ClientSize = new Size(440, 346);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        kind.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        kind.Properties.Items.AddRange(["Parça", "İşçilik"]);
        kind.SelectedIndex = existing?.Kind == QuoteLineKind.Labor ? 1 : 0;
        description.Properties.MaxLength = QuoteLine.DescriptionLimit;
        description.Text = existing?.Description ?? string.Empty;
        quantity.Properties.IsFloatValue = false;
        quantity.Properties.MinValue = 1;
        quantity.Properties.MaxValue = QuoteLine.MaxQuantity;
        quantity.Value = existing?.Quantity ?? 1;
        unitPrice.Properties.IsFloatValue = true;
        unitPrice.Properties.MinValue = 0;
        unitPrice.Properties.MaxValue = QuoteLine.MaxUnitPriceMinor / 100m;
        unitPrice.Properties.Mask.EditMask = "n2";
        unitPrice.Value = (existing?.UnitPriceMinor ?? 0) / 100m;

        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10, Padding = new Padding(18) };
        foreach (var height in new[] { 22, 34, 22, 34, 22, 34, 22, 34, 26, 38 })
        {
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }
        form.Controls.Add(new LabelControl { Text = "Kalem türü" }, 0, 0);
        form.Controls.Add(kind, 0, 1);
        form.Controls.Add(new LabelControl { Text = "Kalem açıklaması" }, 0, 2);
        form.Controls.Add(description, 0, 3);
        form.Controls.Add(new LabelControl { Text = "Adet" }, 0, 4);
        form.Controls.Add(quantity, 0, 5);
        form.Controls.Add(new LabelControl { Text = "Birim fiyat (TL)" }, 0, 6);
        form.Controls.Add(unitPrice, 0, 7);
        var error = new LabelControl { ForeColor = Color.DarkRed, Dock = DockStyle.Fill };
        form.Controls.Add(error, 0, 8);

        var ok = new SimpleButton { Text = "Uygula", Width = 100, Height = 32 };
        var cancel = new SimpleButton { Text = "Vazgeç", DialogResult = DialogResult.Cancel, Width = 100, Height = 32 };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([ok, cancel]);
        form.Controls.Add(buttons, 0, 9);
        Controls.Add(form);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = description;

        ok.Click += (_, _) =>
        {
            description.DoValidate();
            quantity.DoValidate();
            unitPrice.DoValidate();
            if (string.IsNullOrWhiteSpace(description.Text))
            {
                error.Text = "Kalem açıklaması girin.";
                description.Focus();
                return;
            }

            var minor = unitPrice.Value * 100;
            if (minor != decimal.Truncate(minor))
            {
                error.Text = "Birim fiyatı en fazla iki ondalık basamakla girin.";
                unitPrice.Focus();
                return;
            }

            Value = new QuoteLineInput(kind.SelectedIndex == 1 ? QuoteLineKind.Labor : QuoteLineKind.Part,
                description.Text.Trim(), decimal.ToInt32(quantity.Value), decimal.ToInt64(minor));
            DialogResult = DialogResult.OK;
        };
    }

    public QuoteLineInput? Value { get; private set; }
}
