using Microsoft.EntityFrameworkCore.Design;

namespace RepairTwin.Data;

internal sealed class RepairTwinDbContextFactory : IDesignTimeDbContextFactory<RepairTwinDbContext>
{
    public RepairTwinDbContext CreateDbContext(string[] args)
    {
        var path = Path.GetFullPath("repairtwin.dev.sqlite");
        return new RepairTwinDbContext(RepairTwinDbContext.CreateOptions(path));
    }
}
