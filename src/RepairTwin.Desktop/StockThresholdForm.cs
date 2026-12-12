using DevExpress.XtraEditors;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class StockThresholdForm : XtraForm
{
    private readonly CheckEdit trackStock = new() { Text = "İkmal eşiğini kullan", Dock = DockStyle.Fill };
    private readonly SpinEdit threshold = new() { Dock = DockStyle.Fill, AccessibleName = "İkmal eşiği adedi" };

    public StockThresholdForm(string partCode, int? currentThreshold)
    {
        Text = $"{partCode} · İkmal eşiği";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(420, 188);

        trackStock.Checked = currentThreshold.HasValue;
        threshold.Properties.IsFloatValue = false;
        threshold.Properties.MinValue = 0;
        threshold.Properties.MaxValue = StockPart.StockLimit;
        threshold.Value = currentThreshold.GetValueOrDefault();
        threshold.Enabled = trackStock.Checked;
        trackStock.CheckedChanged += (_, _) => threshold.Enabled = trackStock.Checked;

        var save = new SimpleButton { Text = "Kaydet", AutoSize = true };
        var cancel = new SimpleButton { Text = "Vazgeç", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (!trackStock.Checked || threshold.DoValidate())
            {
                DialogResult = DialogResult.OK;
            }
        };
        AcceptButton = save;
        CancelButton = cancel;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([save, cancel]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.Controls.Add(trackStock, 0, 0);
        layout.Controls.Add(threshold, 0, 1);
        layout.Controls.Add(new LabelControl { Text = "Kullanılabilir adet bu eşiğe inince stok kritik görünür.", Dock = DockStyle.Fill }, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);
    }

    public int? Threshold => trackStock.Checked ? decimal.ToInt32(threshold.Value) : null;
}
