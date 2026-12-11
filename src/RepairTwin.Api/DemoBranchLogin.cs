namespace RepairTwin.Api;

public sealed class DemoBranchLogin
{
    internal DemoBranchLogin(int companyId, int branchId, int deviceId, string token)
    {
        CompanyId = companyId;
        BranchId = branchId;
        DeviceId = deviceId;
        Token = token;
    }

    public int CompanyId { get; }
    public int BranchId { get; }
    public int DeviceId { get; }
    public string Token { get; }
    public string StaffId => FormattableString.Invariant($"e1-staff-{CompanyId}-{BranchId}");
}
