using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using RepairTwin.ApiClient;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralAcceptanceForm : XtraForm
{
    private readonly CentralIntakeClient client;
    private readonly SpinEdit deviceInput = new()
    {
        Name = "deviceInput", Dock = DockStyle.Fill, AccessibleName = "Merkezî cihaz numarası"
    };
    private readonly MemoEdit faultInput = new()
    {
        Name = "faultInput", Dock = DockStyle.Fill, AccessibleName = "Arıza açıklaması"
    };
    private readonly SimpleButton conditionButton = new()
    {
        Name = "conditionButton", Text = "Fiziksel kabul bilgileri", Width = 172, Height = 32
    };
    private readonly SimpleButton submitButton = new()
    {
        Name = "submitButton", Text = "Kabul aç", Width = 188, Height = 34
    };
    private readonly SimpleButton closeButton = new() { Name = "closeButton", Text = "Vazgeç", Width = 100, Height = 34 };
    private readonly LabelControl message = new()
    {
        Name = "statusMessage", AccessibleName = "Kabul işlemi sonucu", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None
    };
    private readonly LabelControl conditionStatus = new() { AutoSizeMode = LabelAutoSizeMode.None, Width = 265, Height = 32 };
    private IntakeConditionInput? condition;
    private CentralIntakeSubmission? submission;
    private bool sending;
    private bool hadAmbiguousResponse;

    public string? TrackingNumber { get; private set; }

    public CentralAcceptanceForm(CentralIntakeClient client, int companyId, int branchId)
    {
        this.client = client;
        Text = "Yeni merkezî servis kabulü";
        ClientSize = new Size(640, 420);
        MinimumSize = new Size(610, 430);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        deviceInput.Properties.IsFloatValue = false;
        deviceInput.Properties.MinValue = 1;
        deviceInput.Properties.MaxValue = int.MaxValue;
        deviceInput.Value = 1;
        faultInput.Properties.MaxLength = ServiceRequest.DescriptionLimit;
        message.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        conditionStatus.Text = "Fiziksel bilgi isteğe bağlıdır.";
        message.Text = "Sunucudaki cihaz numarasını ve arıza açıklamasını girin.";
        Controls.Add(BuildLayout(companyId, branchId));

        conditionButton.Click += (_, _) => EditCondition();
        submitButton.Click += async (_, _) => await SubmitAsync();
        closeButton.Click += (_, _) => Close();
        AcceptButton = submitButton;
        CancelButton = closeButton;
    }

    private Control BuildLayout(int companyId, int branchId)
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(18) };
        foreach (var height in new[] { 35, 23, 32, 24, -1, 44, 58, 42 })
        {
            layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        var scope = new LabelControl
        {
            Text = $"Oturum kapsamı  ·  Şirket {companyId}  ·  Şube {branchId}", Dock = DockStyle.Fill,
            AccessibleName = "Kabulün şirket ve şube kapsamı"
        };
        scope.Appearance.FontStyleDelta = FontStyle.Bold;
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(new LabelControl { Text = "Cihaz numarası", Dock = DockStyle.Fill }, 0, 1);
        layout.Controls.Add(deviceInput, 0, 2);
        layout.Controls.Add(new LabelControl { Text = "Arıza açıklaması", Dock = DockStyle.Fill }, 0, 3);
        layout.Controls.Add(faultInput, 0, 4);

        var conditionArea = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        conditionArea.Controls.AddRange([conditionButton, conditionStatus]);
        layout.Controls.Add(conditionArea, 0, 5);
        layout.Controls.Add(message, 0, 6);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.AddRange([submitButton, closeButton]);
        layout.Controls.Add(actions, 0, 7);
        return layout;
    }

    private void EditCondition()
    {
        if (sending || submission is not null)
        {
            return;
        }

        using var dialog = new IntakeConditionDialog("Cihaz kabul bilgileri", condition);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            condition = dialog.Result;
            conditionStatus.Text = "Fiziksel kabul bilgileri eklendi.";
        }
    }

    private async Task SubmitAsync()
    {
        if (sending)
        {
            return;
        }

        if (submission is null)
        {
            try
            {
                submission = client.PrepareAcceptance((int)deviceInput.Value, faultInput.Text, condition);
            }
            catch (ArgumentException)
            {
                message.Text = "Geçerli bir cihaz numarası ve arıza açıklaması girin. Fiziksel kabul bilgilerini kontrol edin.";
                return;
            }
        }

        sending = true;
        UpdateActions();
        message.Text = "Kabul isteği gönderildi. Sunucudan yanıt bekleniyor…";
        try
        {
            TrackingNumber = await client.SubmitAcceptanceAsync(submission);
        }
        catch (HttpRequestException error)
        {
            var refusal = error.StatusCode switch
            {
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => "Sunucu kabul bilgilerini reddetti.",
                HttpStatusCode.Unauthorized => "Oturum anahtarı sunucu tarafından reddedildi.",
                HttpStatusCode.Forbidden => "Bu şubede servis kabulü açma yetkiniz yok.",
                HttpStatusCode.NotFound => "Cihaz bu şubede bulunamadı.",
                HttpStatusCode.MethodNotAllowed => "Sunucu bu kabul işlemini desteklemiyor.",
                HttpStatusCode.Conflict => "Sunucu, isteğin mevcut bir işlemle çakıştığını bildirdi.",
                _ => null
            };
            if (refusal is null || hadAmbiguousResponse)
            {
                KeepForRetry(refusal);
            }
            else
            {
                submission = null;
                message.Text = $"{refusal} Bilgileri kontrol edip yeniden deneyebilirsiniz.";
            }
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or
            JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            KeepForRetry();
        }
        finally
        {
            sending = false;
            UpdateActions();
        }

        if (TrackingNumber is not null)
        {
            DialogResult = DialogResult.OK;
        }
    }

    private void KeepForRetry(string? lastResponse = null)
    {
        hadAmbiguousResponse = true;
        message.Text = (lastResponse is null ? "" : $"{lastResponse} ") +
            "Kabul sunucuda kaydedilmiş olabilir. Aynı isteği yeniden deneyebilir veya pencereyi kapatabilirsiniz.";
    }

    private void UpdateActions()
    {
        var canEdit = !sending && submission is null;
        deviceInput.Enabled = canEdit;
        faultInput.Properties.ReadOnly = !canEdit;
        conditionButton.Enabled = canEdit;
        submitButton.Enabled = !sending;
        closeButton.Enabled = !sending;
        submitButton.Text = hadAmbiguousResponse ? "Aynı isteği yeniden dene" : "Kabul aç";
    }

    protected override void OnFormClosing(FormClosingEventArgs args)
    {
        if (sending || (hadAmbiguousResponse && TrackingNumber is null && !args.Cancel &&
            XtraMessageBox.Show(this,
                "Kabul sunucuda kaydedilmiş olabilir. Bu pencereyi kapatırsanız aynı anahtarla yeniden deneme olanağı sona erer. Kapatmak istiyor musunuz?",
                "Belirsiz kabul isteği", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes))
        {
            args.Cancel = true;
        }
        base.OnFormClosing(args);
    }
}
