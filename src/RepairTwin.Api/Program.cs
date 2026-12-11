using RepairTwin.Api;

var postgres = Environment.GetEnvironmentVariable("REPAIRTWIN_E1_POSTGRES");
var (app, logins) = await ServiceIntakeDemo.CreateAsync(postgres);
foreach (var login in logins)
{
    Console.WriteLine($"Sentetik personel {login.StaffId}, şirket {login.CompanyId}, şube {login.BranchId}, cihaz {login.DeviceId}");
    Console.WriteLine($"Authorization: Bearer {login.Token}");
}

await app.RunAsync();
