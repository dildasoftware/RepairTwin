using RepairTwin.Api;

var (app, logins) = await ServiceIntakeDemo.CreateAsync();
foreach (var login in logins)
{
    Console.WriteLine($"Sentetik personel {login.StaffId}, şirket {login.CompanyId}, şube {login.BranchId}, cihaz {login.DeviceId}");
    Console.WriteLine($"Authorization: Bearer {login.Token}");
}

await app.RunAsync();
