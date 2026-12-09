using DevExpress.XtraEditors;

namespace RepairTwin.Desktop;

internal sealed class CatalogDialog : XtraForm
{
    private readonly TextEdit requiredValue = new() { Dock = DockStyle.Fill };
    private readonly TextEdit optionalValue = new() { Dock = DockStyle.Fill };

    public CatalogDialog(string title, string requiredLabel, string optionalLabel, int requiredLimit, int optionalLimit,
        string initialRequired = "", string? initialOptional = null, bool requireSecondValue = false)
    {
        Text = title;
        ClientSize = new Size(390, 226);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        requiredValue.AccessibleName = requiredLabel;
        optionalValue.AccessibleName = optionalLabel;
        requiredValue.Properties.MaxLength = requiredLimit;
        optionalValue.Properties.MaxLength = optionalLimit;
        requiredValue.Text = initialRequired;
        optionalValue.Text = initialOptional ?? string.Empty;
        var error = new LabelControl { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(163, 43, 52) };
        var save = new SimpleButton { Text = "Kaydet", Width = 100, Height = 34 };
        var cancel = new SimpleButton { Text = "Vazgeç", Width = 100, Height = 34, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(RequiredValue))
            {
                error.Text = $"{requiredLabel} alanını doldurun.";
                requiredValue.Focus();
                return;
            }
            if (requireSecondValue && string.IsNullOrWhiteSpace(OptionalValue))
            {
                error.Text = $"{optionalLabel} alanını doldurun.";
                optionalValue.Focus();
                return;
            }

            DialogResult = DialogResult.OK;
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false
        };
        buttons.Controls.AddRange([save, cancel]);

        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(20) };
        foreach (var height in new[] { 22, 34, 22, 34, 24, 44 })
        {
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }

        fields.Controls.Add(new LabelControl { Text = requiredLabel }, 0, 0);
        fields.Controls.Add(requiredValue, 0, 1);
        fields.Controls.Add(new LabelControl { Text = optionalLabel }, 0, 2);
        fields.Controls.Add(optionalValue, 0, 3);
        fields.Controls.Add(error, 0, 4);
        fields.Controls.Add(buttons, 0, 5);
        Controls.Add(fields);
        AcceptButton = save;
        CancelButton = cancel;
        ActiveControl = requiredValue;
    }

    public string RequiredValue => requiredValue.Text;
    public string OptionalValue => optionalValue.Text;
}
