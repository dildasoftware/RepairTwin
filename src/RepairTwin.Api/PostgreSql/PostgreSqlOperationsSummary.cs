using Npgsql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal sealed class PostgreSqlOperationsSummary(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<CentralOperationsSummary?> ReadAsync(DemoIntakeActor actor, CancellationToken cancellationToken)
    {
        await using var query = source.CreateCommand("""
            WITH permission AS (
                SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed
            ), branch AS (
                SELECT stage.status, q.passed, latest.awaiting_decision
                FROM permission
                JOIN repairtwin_e1.current_service_request_stage stage
                    ON permission.allowed AND stage.company_id = $1 AND stage.branch_id = $2
                LEFT JOIN repairtwin_e1.service_quality_checks q
                    ON stage.status = $7 AND q.company_id = stage.company_id AND q.branch_id = stage.branch_id
                    AND q.request_id = stage.request_id AND q.repair_version = stage.repair_version
                LEFT JOIN LATERAL (
                    SELECT decision.quote_version IS NULL AS awaiting_decision
                    FROM repairtwin_e1.service_quotes quote
                    LEFT JOIN repairtwin_e1.service_quote_decisions decision USING (company_id, branch_id, request_id, quote_version)
                    WHERE quote.company_id = stage.company_id AND quote.branch_id = stage.branch_id AND quote.request_id = stage.request_id
                    ORDER BY quote.quote_version DESC LIMIT 1
                ) latest ON stage.status IN ($5, $6, $7, $9)
            ), totals AS (
                SELECT count(*) FILTER (WHERE status = $5) AS received,
                    count(*) FILTER (WHERE status = $6) AS inspecting,
                    count(*) FILTER (WHERE status = $9) AS rework,
                    count(*) FILTER (WHERE status = $7 AND passed IS NULL) AS waiting_quality,
                    count(*) FILTER (WHERE status = $7 AND passed = false) AS quality_failed,
                    count(*) FILTER (WHERE status = $7 AND passed = true) AS ready_for_delivery,
                    count(*) FILTER (WHERE status = $8) AS delivered,
                    count(*) FILTER (WHERE status = $10) AS cancelled,
                    count(*) FILTER (WHERE status = $11) AS unrepairable,
                    count(*) FILTER (WHERE awaiting_decision) AS waiting_quote
                FROM branch
            )
            SELECT permission.allowed, totals.* FROM permission CROSS JOIN totals
            """);
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadOperations });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.Received });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.UnderInspection });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.Repaired });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.Delivered });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.Rework });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.Cancelled });
        query.Parameters.Add(new NpgsqlParameter { Value = (int)ServiceStatus.Unrepairable });
        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return null;
        }

        return new CentralOperationsSummary(clock.GetUtcNow(), row.GetInt64(1), row.GetInt64(2), row.GetInt64(3), row.GetInt64(4),
            row.GetInt64(5), row.GetInt64(6), row.GetInt64(7), row.GetInt64(8), row.GetInt64(9), row.GetInt64(10));
    }
}
