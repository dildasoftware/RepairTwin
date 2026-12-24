using DevExpress.XtraEditors;
using RepairTwin.ApiClient;

namespace RepairTwin.Desktop;

/// <summary>Oturum sahibinin kendi parolasını değiştirdiği pencere. Parolalar yalnız istek süresince bellekte tutulur.</summary>
internal sealed class CentralPasswordForm : XtraForm
{
    internal const int MinimumLength = 12;
    private readonly CentralIntakeClient client;
    private readonly TextEdit current = PasswordBox("Mevcut parola");
    private readonly TextEdit next = PasswordBox("Yeni parola");
    private readonly TextEdit repeat = PasswordBox("Yeni parola tekrar");
    private readonly LabelControl error = new() { Dock = DockStyle.Fill, ForeColor = Color.DarkRed, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton save = new() { Text = "Parolayı değiştir", Width = 140, Height = 32 };

    public CentralPasswordForm(CentralIntakeClient client)
    {
        this.client = client;
        Text = "Parolamı değiştir";
        ClientSize = new Size(440, 310);
        MinimumSize = new Size(400, 310);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        error.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        var cancel = new SimpleButton { Text = "Vazgeç", Width = 87, Height = 32, DialogResult = DialogResult.Cancel };
        save.Click += async (_, _) => await SaveAsync();
        AcceptButton = save;
        CancelButton = cancel;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([save, cancel]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(16) };
        foreach (var height in new[] { 20, 30, 20, 30, 20, 30 })
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.Controls.Add(new LabelControl { Text = "Mevcut parola" }, 0, 0);
        layout.Controls.Add(current, 0, 1);
        layout.Controls.Add(new LabelControl { Text = $"Yeni parola (en az {MinimumLength} karakter)" }, 0, 2);
        layout.Controls.Add(next, 0, 3);
        layout.Controls.Add(new LabelControl { Text = "Yeni parola tekrar" }, 0, 4);
        layout.Controls.Add(repeat, 0, 5);
        layout.Controls.Add(error, 0, 6);
        layout.Controls.Add(actions, 0, 7);
        Controls.Add(layout);
        ActiveControl = current;
    }

    internal static TextEdit PasswordBox(string name)
    {
        var box = new TextEdit { Dock = DockStyle.Fill, AccessibleName = name };
        box.Properties.UseSystemPasswordChar = true;
        box.Properties.MaxLength = 128;
        return box;
    }

    private async Task SaveAsync()
    {
        if (current.Text.Length == 0)
        {
            error.Text = "Mevcut parolanızı girin.";
            return;
        }

        if (next.Text.Length < MinimumLength || string.IsNullOrWhiteSpace(next.Text))
        {
            error.Text = $"Yeni parola en az {MinimumLength} karakter olmalıdır.";
            return;
        }

        if (next.Text != repeat.Text)
        {
            error.Text = "Yeni parolalar eşleşmiyor.";
            return;
        }

        save.Enabled = false;
        try
        {
            await client.ChangeOwnPasswordAsync(current.Text, next.Text);
            DialogResult = DialogResult.OK;
        }
        catch (Exception failure) when (failure is HttpRequestException or TaskCanceledException)
        {
            error.Text = failure.Message;
            current.Text = "";
            current.Focus();
        }
        finally
        {
            save.Enabled = true;
        }
    }
}
