using System.Runtime.InteropServices;
using RepairTwin.Application;

namespace RepairTwin.Desktop;

internal sealed partial class IntakeForm
{
    private async Task SaveReceiptAsync(ServiceReceiptKind kind)
    {
        if (selectedRequest is not { } selected)
        {
            return;
        }

        await RunAsync(async workspace =>
        {
            var receipt = await workspace.Receipts.LoadAsync(selected.TrackingNumber, kind);
            if (receipt is null)
            {
                SetMessage(kind == ServiceReceiptKind.Delivery
                    ? "Teslim fişi için tamamlanmış bir teslim kaydı gerekli."
                    : "Servis kaydı bulunamadı.", isError: true);
                return;
            }

            var suffix = kind == ServiceReceiptKind.Delivery ? "teslim" : "kabul";
            using var dialog = new SaveFileDialog
            {
                Title = kind == ServiceReceiptKind.Delivery ? "Teslim fişini kaydet" : "Kabul fişini kaydet",
                Filter = "PDF belgesi (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = $"{receipt.TrackingNumber}-{suffix}.pdf"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            try
            {
                WriteReceiptFile(receipt, dialog.FileName);
                SetMessage($"{receipt.TrackingNumber} fişi kaydedildi.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ExternalException)
            {
                SetMessage("PDF kaydedilemedi. Dosyanın açık olup olmadığını ve klasör yazma iznini kontrol edin.", isError: true);
            }
        });
    }

    private static void WriteReceiptFile(ServiceReceipt receipt, string destination)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        var temporary = Path.Combine(folder, $".repairtwin-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                ServiceReceiptPdf.Export(receipt, stream);
            }

            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
