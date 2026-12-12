using DevExpress.XtraEditors;
using RepairTwin.Core;

namespace RepairTwin.Desktop;

internal sealed partial class IntakeForm
{
    private async Task CloseOrShowReasonAsync()
    {
        if (selectedRequest is not { } selected || selected.History.LastOrDefault() is not { } change)
        {
            return;
        }

        if (change.ClosureReason is { } recordedReason)
        {
            XtraMessageBox.Show(this, recordedReason, $"{selected.TrackingNumber} · {StatusText(selected.Status)}",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!ServiceRequest.CanCloseTo(selected.Status, ServiceStatus.Cancelled))
        {
            return;
        }

        using var dialog = new ServiceClosureForm(selected.TrackingNumber,
            ServiceRequest.CanCloseTo(selected.Status, ServiceStatus.Unrepairable));
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        await RunAsync(async workspace =>
        {
            if (!await workspace.Intake.CloseAsync(selected.TrackingNumber, change.Id, dialog.Outcome, dialog.Reason))
            {
                SetMessage("Servis kaydı bulunamadı.", isError: true);
                return;
            }

            await ReloadRequestsAsync(workspace, selected.TrackingNumber);
            await ShowDetailsAsync(workspace, await workspace.Intake.FindAsync(selected.TrackingNumber));
            SetMessage($"{selected.TrackingNumber} · {StatusText(dialog.Outcome)}");
        });
    }
}
