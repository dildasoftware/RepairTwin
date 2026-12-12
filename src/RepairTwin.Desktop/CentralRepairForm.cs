using DevExpress.XtraEditors;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralRepairForm : XtraForm
{
    private readonly MemoEdit note = new() { Dock = DockStyle.Fill, AccessibleName = "Yapılan onarımın notu" };

    public CentralRepairForm(string trackingNumber)
    {
        Text = $"{trackingNumber} · Onarımı tamamla";
        ClientSize = new Size(600, 340);
        MinimumSize = new Size(510, 305);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        note.Properties.MaxLength = ServiceRequest.RepairNoteLimit;
        var error = new LabelControl { Dock = DockStyle.Fill, ForeColor = Color.DarkRed, AutoSizeMode = LabelAutoSizeMode.None };
        var save = new SimpleButton { Text = "Onarımı kaydet", Width = 126, Height = 32 };
        var cancel = new SimpleButton { Text = "Vazgeç", Width = 87, Height = 32, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(note.Text))
            {
                error.Text = "Yapılan onarımı yazın.";
                note.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
        };
        AcceptButton = save;
        CancelButton = cancel;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([save, cancel]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.Controls.Add(new LabelControl { Text = "Yapılan onarım", Dock = DockStyle.Fill }, 0, 0);
        layout.Controls.Add(note, 0, 1);
        layout.Controls.Add(error, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);
        ActiveControl = note;
    }

    public string RepairNote => note.Text;
}
