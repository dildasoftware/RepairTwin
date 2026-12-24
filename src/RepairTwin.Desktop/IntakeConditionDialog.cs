using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class IntakeConditionDialog : XtraForm
{
    private readonly ComboBoxEdit appearance = new() { Dock = DockStyle.Fill, AccessibleName = "Cihazın fiziksel durumu" };
    private readonly TextEdit accessories = new() { Dock = DockStyle.Fill, AccessibleName = "Teslim alınan aksesuarlar" };
    private readonly MemoEdit note = new() { Dock = DockStyle.Fill, AccessibleName = "Fiziksel durum notu" };

    public IntakeConditionInput? Result { get; private set; }

    public IntakeConditionDialog(string title, IntakeConditionInput? initial, bool readOnly = false)
    {
        Text = title;
        ClientSize = new Size(550, 330);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        appearance.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        appearance.Properties.Items.AddRange(["Durum seçin", "İncelenmedi", "Görünür hasar yok", "Kullanım izi var", "Görünür hasar var"]);
        appearance.SelectedIndex = initial is null ? 0 : (int)initial.Appearance;
        appearance.Properties.ReadOnly = readOnly;
        accessories.Properties.MaxLength = IntakeCondition.AccessoriesLimit;
        accessories.Properties.NullValuePrompt = readOnly ? "Aksesuar bilgisi girilmemiş" : "Örneğin şarj cihazı ve taşıma çantası";
        accessories.Text = initial?.Accessories ?? string.Empty;
        accessories.Properties.ReadOnly = readOnly;
        note.Properties.MaxLength = IntakeCondition.NoteLimit;
        note.Text = initial?.Note ?? string.Empty;
        note.Properties.ReadOnly = readOnly;

        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(18) };
        foreach (var height in new[] { 25, 35, 25, 35, 25, -1, 30, 42 })
        {
            fields.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        fields.Controls.Add(new LabelControl { Text = "Fiziksel durum" }, 0, 0);
        fields.Controls.Add(appearance, 0, 1);
        fields.Controls.Add(new LabelControl { Text = "Teslim alınan aksesuarlar (isteğe bağlı)" }, 0, 2);
        fields.Controls.Add(accessories, 0, 3);
        fields.Controls.Add(new LabelControl { Text = "Durum notu (görünür hasarda zorunlu)" }, 0, 4);
        fields.Controls.Add(note, 0, 5);
        var error = new LabelControl { Dock = DockStyle.Fill, ForeColor = Color.DarkRed, AutoSizeMode = LabelAutoSizeMode.None };
        fields.Controls.Add(error, 0, 6);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var close = new SimpleButton { Text = readOnly ? "Kapat" : "Vazgeç", Width = 100, Height = 33, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(close);
        CancelButton = close;
        if (!readOnly)
        {
            var save = new SimpleButton { Text = "Bilgileri kullan", Width = 115, Height = 33 };
            buttons.Controls.Add(save);
            save.Click += (_, _) =>
            {
                var input = new IntakeConditionInput((DeviceAppearance)appearance.SelectedIndex, accessories.Text, note.Text);
                try
                {
                    var validated = IntakeCondition.Capture(input);
                    Result = new IntakeConditionInput(validated.Appearance, validated.Accessories, validated.Note);
                    DialogResult = DialogResult.OK;
                }
                catch (ArgumentException failure)
                {
                    error.Text = RepairTwin.Application.UserMessage.From(failure);
                }
            };
            AcceptButton = save;
        }
        fields.Controls.Add(buttons, 0, 7);
        Controls.Add(fields);
    }
}
