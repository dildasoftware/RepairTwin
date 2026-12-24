using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using RepairTwin.ApiClient;

namespace RepairTwin.Desktop;

internal sealed class CentralAcceptanceOutcomeForm : XtraForm
{
    private readonly CentralIntakeClient client;
    private readonly TextEdit reference = new() { Dock = DockStyle.Fill, AccessibleName = "Kabul işlem referansı" };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton lookup = new() { Text = "Sonucu sorgula", Width = 125, Height = 32 };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 82, Height = 32, DialogResult = DialogResult.Cancel };
    private bool busy;

    public string? TrackingNumber { get; private set; }

    public CentralAcceptanceOutcomeForm(CentralIntakeClient client, int companyId, int branchId)
    {
        this.client = client;
        Text = "Kabul sonucunu bul";
        ClientSize = new Size(550, 235);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        reference.Properties.MaxLength = 128;
        message.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        message.Text = "Önceki kabulden kopyaladığınız referansı girin.";

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        var scope = new LabelControl { Dock = DockStyle.Fill, Text = $"Şirket {companyId}  ·  Şube {branchId}" };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([lookup, close]);
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(new LabelControl { Text = "İşlem referansı", Dock = DockStyle.Fill }, 0, 1);
        layout.Controls.Add(reference, 0, 2);
        layout.Controls.Add(message, 0, 3);
        layout.Controls.Add(actions, 0, 4);
        Controls.Add(layout);

        lookup.Click += async (_, _) => await FindAsync();
        AcceptButton = lookup;
        CancelButton = close;
        ActiveControl = reference;
        FormClosing += (_, args) => args.Cancel = busy;
    }

    private async Task FindAsync()
    {
        if (busy)
        {
            return;
        }

        SetBusy(true);
        message.Text = "Önceki kabul sorgulanıyor…";
        try
        {
            TrackingNumber = await client.FindAcceptanceOutcomeAsync(reference.Text.Trim());
            if (TrackingNumber is null)
            {
                message.Text = "Kabul bu oturumda doğrulanamadı. Referansı, personeli ve şubeyi kontrol edin.";
            }
        }
        catch (ArgumentException error)
        {
            message.Text = RepairTwin.Application.UserMessage.From(error);
        }
        catch (HttpRequestException error)
        {
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu şubede kabul sonucunu sorgulama yetkiniz yok.",
                _ => "Sunucu sonucu doğrulayamadı. Bağlantıyı kontrol edip tekrar sorgulayın."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            message.Text = "Sunucu sonucu doğrulayamadı. Biraz sonra tekrar sorgulayın.";
        }
        finally
        {
            SetBusy(false);
        }

        if (TrackingNumber is not null)
        {
            DialogResult = DialogResult.OK;
        }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        reference.Enabled = !value;
        lookup.Enabled = !value;
        close.Enabled = !value;
    }
}
