namespace RepairTwin.Api;

public sealed class DemoBranchLogin
{
    internal DemoBranchLogin(int companyId, int branchId, int deviceId, string staffId, string token)
    {
        CompanyId = companyId;
        BranchId = branchId;
        DeviceId = deviceId;
        StaffId = staffId;
        Token = token;
    }

    public int CompanyId { get; }
    public int BranchId { get; }
    public int DeviceId { get; }
    public string Token { get; }
    public string StaffId { get; }
}
