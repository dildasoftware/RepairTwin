using System.Text;
using RepairTwin.Api;

var postgres = Environment.GetEnvironmentVariable("REPAIRTWIN_E1_POSTGRES");
if (args is ["set-password", var staffId])
{
    // Parola komut satırından alınmaz; geçmişe ve süreç listesine düşmemesi için maskeli okunur (ADR-001, karar 5).
    if (string.IsNullOrWhiteSpace(postgres))
    {
        Console.Error.WriteLine("REPAIRTWIN_E1_POSTGRES ortam değişkenini ayarlayın.");
        return 2;
    }

    var password = ReadMasked("Yeni parola: ");
    if (password != ReadMasked("Parolayı tekrar girin: "))
    {
        Console.Error.WriteLine("Parolalar eşleşmedi.");
        return 1;
    }

    try
    {
        await ServiceIntakeDemo.SetStaffPasswordAsync(postgres, staffId, password);
    }
    catch (ArgumentException error)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }

    Console.WriteLine($"{staffId} için parola kaydedildi; açık oturumlar kapatıldı.");
    return 0;
}

ApiListenerOptions? listener;
try
{
    listener = ApiListenerOptions.FromEnvironment(Environment.GetEnvironmentVariable);
}
catch (Exception error) when (error is InvalidOperationException or System.Security.Cryptography.CryptographicException or IOException)
{
    Console.Error.WriteLine($"Dinleyici yapılandırılamadı: {error.Message}");
    return 2;
}

var (app, logins) = await ServiceIntakeDemo.CreateAsync(postgres, listener);
// Oturum anahtarları gizli bilgidir; konsola ve günlüklere yalnızca açık geliştirme bayrağıyla yazılır (ADR-001, 2. dilim).
var printDemoTokens = args.Contains("--demo-tokens", StringComparer.OrdinalIgnoreCase);
foreach (var login in logins)
{
    Console.WriteLine($"Sentetik personel {login.StaffId}, şirket {login.CompanyId}, şube {login.BranchId}, cihaz {login.DeviceId}");
    if (printDemoTokens)
    {
        Console.WriteLine($"Authorization: Bearer {login.Token}");
    }
}

if (!printDemoTokens)
{
    Console.WriteLine(string.IsNullOrWhiteSpace(postgres)
        ? "Demo anahtarları gizli. Görmek için API'yi --demo-tokens ile başlatın."
        : "Giriş için personel parolası atayın: RepairTwin.Api set-password <personel>. Demo anahtarları için --demo-tokens.");
}

await app.RunAsync();
return 0;

static string ReadMasked(string prompt)
{
    Console.Write(prompt);
    var text = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return text.ToString();
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (text.Length > 0)
            {
                text.Length--;
            }
        }
        else if (!char.IsControl(key.KeyChar))
        {
            text.Append(key.KeyChar);
        }
    }
}
