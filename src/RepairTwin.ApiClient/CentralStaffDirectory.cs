namespace RepairTwin.ApiClient;

public sealed record CentralStaffMember(string StaffId, bool Active, IReadOnlyList<string> Roles, bool HasPassword, bool Locked);

public sealed record CentralStaffDirectory(IReadOnlyList<CentralStaffMember> Staff, IReadOnlyList<string> AvailableRoles);
