using System.Security.Cryptography;
using System.Text;
using RepairTwin.Data;

namespace RepairTwin.Api;

internal sealed class DemoBranchDirectory
{
    private const int TokenBytes = 32;

    public IReadOnlyList<DemoBranchLogin> Logins { get; private set; } = [];

    public void LoadLogins(IEnumerable<DemoBranchLogin> logins) => Logins = Array.AsReadOnly(logins.ToArray());

    public async Task SeedAsync(IntakeWorkspace workspace)
    {
        const int companyId = 1;
        Logins = Array.AsReadOnly(new[]
        {
            await SeedBranchAsync(workspace, companyId, 1),
            await SeedBranchAsync(workspace, companyId, 2)
        });
    }

    public int DeviceIdFor(int companyId, int branchId) =>
        Logins.Single(login => login.CompanyId == companyId && login.BranchId == branchId).DeviceId;

    public DemoBranchLogin? Authenticate(string? token)
    {
        if (token is null || token.Length != TokenBytes * 2)
        {
            return null;
        }

        var supplied = Encoding.ASCII.GetBytes(token);
        return Logins.SingleOrDefault(login =>
            CryptographicOperations.FixedTimeEquals(supplied, Encoding.ASCII.GetBytes(login.Token)));
    }

    private static async Task<DemoBranchLogin> SeedBranchAsync(IntakeWorkspace workspace, int companyId, int branchId)
    {
        var customerId = await workspace.AddCustomerAsync($"E1 Demo Müşteri {branchId}", null);
        var deviceId = await workspace.AddDeviceAsync(customerId, $"E1 Demo Cihaz {branchId}", $"E1-DEMO-{branchId:D3}");
        return CreateLogin(companyId, branchId, deviceId, FormattableString.Invariant($"e1-staff-{companyId}-{branchId}"));
    }

    public static DemoBranchLogin CreateLogin(int companyId, int branchId, int deviceId, string staffId) =>
        new(companyId, branchId, deviceId, staffId, Convert.ToHexString(RandomNumberGenerator.GetBytes(TokenBytes)));
}
