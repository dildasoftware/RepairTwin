using System.Globalization;
using System.Net;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed class CentralWorkOrderForm : XtraForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly WorkPriority[] Priorities = [WorkPriority.Normal, WorkPriority.High, WorkPriority.Urgent];
    private readonly CentralIntakeClient client;
    private readonly string trackingNumber;
    private readonly bool planningAllowed;
    private readonly LookUpEdit technician = new() { Dock = DockStyle.Fill, AccessibleName = "Atanacak teknisyen" };
    private readonly ComboBoxEdit priority = new() { Dock = DockStyle.Fill, AccessibleName = "İş emri önceliği" };
    private readonly LabelControl current = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly LabelControl message = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton save = new() { Text = "Atamayı kaydet", Width = 124, Height = 32 };
    private readonly SimpleButton reload = new() { Text = "Yenile", Width = 90, Height = 32 };
    private readonly SimpleButton history = new() { Text = "Atama geçmişi", Width = 120, Height = 32 };
    private readonly SimpleButton parts = new() { Text = "İş emri parçaları", Dock = DockStyle.Fill };
    private readonly SimpleButton quotes = new() { Text = "Teklifler", Dock = DockStyle.Fill };
    private readonly SimpleButton close = new() { Text = "Kapat", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
    private CentralWorkOrderView? snapshot;
    private bool busy;

    public CentralWorkOrderForm(CentralIntakeClient client, string trackingNumber, int companyId, int branchId, bool planningAllowed)
    {
        this.client = client;
        this.trackingNumber = trackingNumber;
        this.planningAllowed = planningAllowed;
        Text = $"{trackingNumber} · İş emri planı";
        ClientSize = new Size(625, 322);
        MinimumSize = new Size(580, 345);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        technician.Properties.DisplayMember = nameof(WorkshopTechnician.Name);
        technician.Properties.ValueMember = nameof(WorkshopTechnician.Id);
        technician.Properties.NullText = "Teknisyen seçin";
        technician.Properties.ShowHeader = false;
        technician.Properties.Columns.Add(new LookUpColumnInfo(nameof(WorkshopTechnician.Name)));
        priority.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        priority.Properties.Items.AddRange(Priorities.Select(PriorityText).ToArray());
        priority.SelectedIndex = 0;
        current.Appearance.FontStyleDelta = FontStyle.Bold;
        message.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(16) };
        foreach (var height in new[] { 28, 29, 23, 36, 23, 36, -1, 40 })
        {
            layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }
        var scope = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        scope.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        scope.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        scope.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        scope.Controls.Add(new LabelControl { Text = $"Şirket {companyId}  ·  Şube {branchId}", Dock = DockStyle.Fill }, 0, 0);
        scope.Controls.Add(parts, 1, 0);
        scope.Controls.Add(quotes, 2, 0);
        layout.Controls.Add(scope, 0, 0);
        layout.Controls.Add(current, 0, 1);
        layout.Controls.Add(new LabelControl { Text = "Şubedeki aktif teknisyen", Dock = DockStyle.Fill }, 0, 2);
        layout.Controls.Add(technician, 0, 3);
        layout.Controls.Add(new LabelControl { Text = "Öncelik", Dock = DockStyle.Fill }, 0, 4);
        layout.Controls.Add(priority, 0, 5);
        layout.Controls.Add(message, 0, 6);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.AddRange([save, close, reload, history]);
        layout.Controls.Add(buttons, 0, 7);
        Controls.Add(layout);

        Shown += async (_, _) => await ReloadAsync();
        reload.Click += async (_, _) => await ReloadAsync();
        save.Click += async (_, _) => await SaveAsync();
        history.Click += (_, _) =>
        {
            using var dialog = new CentralWorkOrderHistoryForm(client, trackingNumber, companyId, branchId);
            dialog.ShowDialog(this);
        };
        parts.Click += (_, _) =>
        {
            using var dialog = new CentralWarehouseStockForm(client, companyId, branchId, trackingNumber);
            dialog.ShowDialog(this);
        };
        quotes.Click += (_, _) =>
        {
            using var dialog = new CentralQuoteForm(client, trackingNumber, planningAllowed);
            dialog.ShowDialog(this);
        };
        technician.EditValueChanged += (_, _) => UpdateActions();
        priority.SelectedIndexChanged += (_, _) => UpdateActions();
        FormClosing += (_, args) => args.Cancel = busy;
        AcceptButton = save;
        CancelButton = close;
        UpdateActions();
    }

    private Task ReloadAsync() => RunAsync(async () =>
    {
        if (!planningAllowed)
        {
            SetSnapshot(await client.ReadWorkOrderAsync(trackingNumber));
            message.Text = "Kayıtlı iş emri ataması.";
            return;
        }

        var candidates = client.ListWorkshopTechniciansAsync();
        var workOrder = client.ReadWorkOrderAsync(trackingNumber);
        await Task.WhenAll(candidates, workOrder);
        var available = await candidates;
        technician.Properties.DataSource = available;
        SetSnapshot(await workOrder);
        message.Text = available.Count == 0 ? "Bu şubede atamaya uygun aktif teknisyen bulunamadı." : "Teknisyeni ve önceliği seçin.";
    });

    private Task SaveAsync()
    {
        if (snapshot is not { } previous || technician.EditValue is not int technicianId || priority.SelectedIndex < 0)
        {
            return Task.CompletedTask;
        }

        var assignment = new AssignWorkOrder(technicianId, Priorities[priority.SelectedIndex]);
        return RunAsync(async () =>
        {
            SetSnapshot(await client.AssignWorkOrderAsync(trackingNumber, assignment, previous));
            message.Text = "İş emri ataması kaydedildi.";
        });
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        message.Text = "Sunucudan yanıt bekleniyor…";
        UpdateActions();
        try
        {
            await operation();
        }
        catch (HttpRequestException error)
        {
            ClearSnapshot();
            message.Text = error.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Oturum anahtarı reddedildi. Yeni bir oturum açın.",
                HttpStatusCode.Forbidden => "Bu şubede iş emri planlama yetkiniz yok.",
                HttpStatusCode.NotFound => "Servis kaydı veya merkezî iş emri bulunamadı.",
                HttpStatusCode.PreconditionFailed => "İş emri başka bir oturumda değişti. Güncel atamayı görmek için yenileyin.",
                HttpStatusCode.Conflict => "Güncel durumda atama kaydedilemedi. Servis kaydını ve teknisyen listesini yeniden açın.",
                _ => "Atama sonucu doğrulanamadı. Güncel iş emrini görmek için yenileyin."
            };
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or JsonException or
            InvalidOperationException or NotSupportedException)
        {
            ClearSnapshot();
            message.Text = "Atama sonucu doğrulanamadı. Güncel iş emrini görmek için yenileyin.";
        }
        finally
        {
            busy = false;
            UpdateActions();
        }
    }

    private void SetSnapshot(CentralWorkOrderView view)
    {
        snapshot = view;
        var order = view.Order;
        current.Text = order is null ? "Henüz iş emri ataması yok" :
            $"{order.TechnicianName}  ·  {PriorityText(order.Priority)}  ·  Sürüm {order.Revision}  ·  {order.UpdatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Turkish)}";
        technician.EditValue = technician.Properties.DataSource is IReadOnlyList<WorkshopTechnician> available && order is not null &&
            available.Any(person => person.Id == order.TechnicianId) ? order.TechnicianId : null;
        priority.SelectedIndex = order is null ? 0 : Array.IndexOf(Priorities, order.Priority);
    }

    private void ClearSnapshot()
    {
        snapshot = null;
        current.Text = "İş emri güncel olarak yüklenmedi";
        technician.EditValue = null;
        technician.Properties.DataSource = null;
    }

    private void UpdateActions()
    {
        reload.Enabled = close.Enabled = history.Enabled = !busy;
        parts.Enabled = quotes.Enabled = !busy && snapshot?.Order is not null;
        technician.Enabled = priority.Enabled = !busy && planningAllowed && snapshot is not null;
        save.Enabled = !busy && planningAllowed && snapshot is not null && technician.EditValue is int && priority.SelectedIndex >= 0;
    }

    internal static string PriorityText(WorkPriority value) => value switch
    {
        WorkPriority.Normal => "Normal",
        WorkPriority.High => "Yüksek",
        WorkPriority.Urgent => "Acil",
        _ => value.ToString()
    };
}
