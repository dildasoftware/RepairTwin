using Npgsql;
using NpgsqlTypes;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal sealed class PostgreSqlIntakeQueue(NpgsqlDataSource source)
{
    public async Task<IntakeQueuePage?> ReadAsync(DemoIntakeActor actor, int limit, IntakeQueueCursor? cursor, bool assignedOnly,
        CancellationToken cancellationToken)
    {
        await using var query = source.CreateCommand("""
            WITH permission AS (
                SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed
            )
            SELECT permission.allowed, page.request_id, page.device_id, page.received_at, page.under_inspection, page.priority,
                page.repaired, page.delivered, page.rework, page.closure
            FROM permission
            LEFT JOIN LATERAL (
                SELECT r.request_id, r.device_id, r.received_at, EXISTS (
                    SELECT 1 FROM repairtwin_e1.service_request_inspections i
                    WHERE i.company_id = r.company_id AND i.branch_id = r.branch_id AND i.request_id = r.request_id
                ) AS under_inspection, w.priority, EXISTS (
                    SELECT 1 FROM repairtwin_e1.service_request_repairs p
                    WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                ) AS repaired, EXISTS (
                    SELECT 1 FROM repairtwin_e1.service_request_deliveries d
                    WHERE d.company_id = r.company_id AND d.branch_id = r.branch_id AND d.request_id = r.request_id
                ) AS delivered, EXISTS (
                    SELECT 1 FROM repairtwin_e1.service_request_reworks rw WHERE rw.company_id = r.company_id AND rw.branch_id = r.branch_id
                        AND rw.request_id = r.request_id AND rw.request_version = r.version
                ) AS rework, closed.outcome AS closure
                FROM repairtwin_e1.service_requests r
                LEFT JOIN repairtwin_e1.service_request_closures closed
                    ON closed.company_id = r.company_id AND closed.branch_id = r.branch_id AND closed.request_id = r.request_id
                LEFT JOIN repairtwin_e1.work_order_assignments w
                    ON $8 AND w.company_id = r.company_id AND w.branch_id = r.branch_id AND w.request_id = r.request_id
                LEFT JOIN repairtwin_e1.branch_technicians t
                    ON t.company_id = w.company_id AND t.branch_id = w.branch_id AND t.technician_id = w.technician_id
                WHERE permission.allowed AND r.company_id = $1 AND r.branch_id = $2
                    AND (NOT $8 OR t.staff_id = $3)
                    AND ($5 IS NULL OR (r.received_at, r.request_id) < ($5, $6))
                ORDER BY r.received_at DESC, r.request_id DESC
                LIMIT $7
            ) page ON TRUE
            ORDER BY page.received_at DESC NULLS LAST, page.request_id DESC NULLS LAST
            """);
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = assignedOnly ? DemoBranchAccess.ReadAssignedQueue : DemoBranchAccess.ReadQueue });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz,
            Value = (object?)cursor?.ReceivedAt.ToUniversalTime() ?? DBNull.Value });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer,
            Value = (object?)cursor?.RequestId ?? DBNull.Value });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });
        query.Parameters.Add(new NpgsqlParameter { Value = assignedOnly });

        await using var reader = await query.ExecuteReaderAsync(cancellationToken);
        var items = new List<IntakeQueueItem>(limit);
        var lastId = 0;
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return null;
            }
            if (reader.IsDBNull(1))
            {
                break;
            }
            if (items.Count == limit)
            {
                return new IntakeQueuePage(items, new IntakeQueueCursor(items[^1].ReceivedAt, lastId));
            }

            lastId = reader.GetInt32(1);
            var status = !reader.IsDBNull(9) ? (ServiceStatus)reader.GetInt32(9) :
                reader.GetBoolean(7) ? ServiceStatus.Delivered : reader.GetBoolean(8) ? ServiceStatus.Rework :
                reader.GetBoolean(6) ? ServiceStatus.Repaired : reader.GetBoolean(4) ? ServiceStatus.UnderInspection : ServiceStatus.Received;
            var priority = reader.IsDBNull(5) ? (WorkPriority?)null : (WorkPriority)reader.GetInt32(5);
            items.Add(new IntakeQueueItem(ServiceRequest.FormatTrackingNumber(lastId), reader.GetInt32(2),
                reader.GetFieldValue<DateTimeOffset>(3), status, priority));
        }

        return new IntakeQueuePage(items, null);
    }
}
