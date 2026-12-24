using DevExpress.LookAndFeel;
using RepairTwin.Data;

namespace RepairTwin.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        UserLookAndFeel.Default.SetSkinStyle("Office 2019 Colorful");
        DevExpress.XtraEditors.Controls.Localizer.Active = new TurkishEditorsLocalizer();

        if (args.Contains("--central-demo", StringComparer.OrdinalIgnoreCase))
        {
            // Varsayılan giriş personel parolasıyladır; eski sentetik anahtar yalnızca açık bayrakla kullanılır (ADR-001).
            var demoToken = args.Contains("--demo-token", StringComparer.OrdinalIgnoreCase);
            System.Windows.Forms.Application.Run(new CentralIntakeForm(demoToken));
            return;
        }

        string databasePath;
        try
        {
            var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var overridePath = Environment.GetEnvironmentVariable("REPAIRTWIN_DB_PATH");
            databasePath = Path.GetFullPath(string.IsNullOrWhiteSpace(overridePath)
                ? Path.Combine(localData, "RepairTwin", "repairtwin.sqlite")
                : overridePath);
            var parent = Path.GetDirectoryName(databasePath);
            if (parent is null || Path.EndsInDirectorySeparator(databasePath))
            {
                throw new ArgumentException("Veritabanı için bir dosya yolu gerekir.");
            }

            Directory.CreateDirectory(parent);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("Veritabanı yolu kullanılamadı. Dosya yolunu ve klasör erişimini kontrol edin.",
                "RepairTwin AI", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        System.Windows.Forms.Application.Run(new IntakeForm(RepairTwinDbContext.CreateOptions(databasePath)));
    }
}
