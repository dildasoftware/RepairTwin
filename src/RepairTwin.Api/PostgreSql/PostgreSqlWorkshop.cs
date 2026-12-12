using Npgsql;
using RepairTwin.Application;

namespace RepairTwin.Api.PostgreSql;

internal sealed class PostgreSqlWorkshop(NpgsqlDataSource source)
{
    public async Task<IReadOnlyList<WorkshopTechnician>?> ListTechniciansAsync(DemoIntakeActor actor,
        CancellationToken cancellationToken)
    {
        await using var query = source.CreateCommand("""
            WITH permission AS (
                SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed
            )
            SELECT permission.allowed, eligible.technician_id, eligible.display_name
            FROM permission
            LEFT JOIN LATERAL (
                SELECT t.technician_id, t.display_name
                FROM repairtwin_e1.branch_technicians t
                JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id, staff_id)
                WHERE permission.allowed AND t.company_id = $1 AND t.branch_id = $2 AND m.active
            ) eligible ON TRUE
            ORDER BY eligible.display_name, eligible.technician_id
            """);
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.PlanWorkOrder });

        await using var reader = await query.ExecuteReaderAsync(cancellationToken);
        var technicians = new List<WorkshopTechnician>();
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return null;
            }
            if (!reader.IsDBNull(1))
            {
                technicians.Add(new WorkshopTechnician(reader.GetInt32(1), reader.GetString(2)));
            }
        }

        return technicians;
    }
}
