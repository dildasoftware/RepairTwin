using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class ServiceClosureForm : XtraForm
{
    private readonly ComboBoxEdit outcome = new() { Dock = DockStyle.Fill, AccessibleName = "Kapanış türü" };
    private readonly MemoEdit reason = new() { Dock = DockStyle.Fill, AccessibleName = "Kapanış gerekçesi" };

    public ServiceClosureForm(string trackingNumber, bool canMarkUnrepairable)
    {
        Text = $"{trackingNumber} · Servis kaydını kapat";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(465, 280);
        outcome.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        outcome.Properties.Items.Add("İptal edildi");
        if (canMarkUnrepairable)
        {
            outcome.Properties.Items.Add("Onarılamaz");
        }
        outcome.SelectedIndex = 0;
        reason.Properties.MaxLength = ServiceRequest.ClosureReasonLimit;

        var save = new SimpleButton { Text = "Kaydı kapat", AutoSize = true };
        var cancel = new SimpleButton { Text = "Vazgeç", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(reason.Text))
            {
                XtraMessageBox.Show(this, "Kapanış gerekçesini yazın.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                reason.Focus();
                return;
            }

            DialogResult = DialogResult.OK;
        };
        AcceptButton = save;
        CancelButton = cancel;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([save, cancel]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 6 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        AddLabel("Kapanış türü", 0);
        layout.Controls.Add(outcome, 0, 1);
        AddLabel("Kapanış gerekçesi", 2);
        layout.Controls.Add(reason, 0, 3);
        AddLabel("Kapanışta bu işe ait açık parça rezervasyonları çözülür.", 4);
        layout.Controls.Add(actions, 0, 5);
        Controls.Add(layout);

        void AddLabel(string text, int row) => layout.Controls.Add(new LabelControl { Text = text, Dock = DockStyle.Fill }, 0, row);
    }

    public ServiceStatus Outcome => outcome.SelectedIndex == 1 ? ServiceStatus.Unrepairable : ServiceStatus.Cancelled;
    public string Reason => reason.Text;
}
