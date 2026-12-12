using Npgsql;
using NpgsqlTypes;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal enum WorkOrderPlanOutcome { Saved, MissingRequest, MissingTechnician, Stale, RepairCompleted, Closed }

internal sealed record WorkOrderPlanResult(WorkOrderPlanOutcome Outcome, CentralWorkOrder? Order = null);

internal sealed record WorkOrderPlanRead(bool Allowed, bool Exists, CentralWorkOrder? Order);

internal sealed record WorkOrderHistoryRead(bool Allowed, WorkOrderHistoryPage? Page);

internal sealed class PostgreSqlWorkOrderPlans(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<WorkOrderPlanRead> ReadAsync(DemoIntakeActor actor, int requestId, CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $5) AS allowed)
            SELECT permission.allowed, r.request_id, o.technician_id, o.technician_name, o.priority, o.revision, o.updated_at
            FROM permission
            LEFT JOIN repairtwin_e1.service_requests r
                ON permission.allowed AND r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
            LEFT JOIN repairtwin_e1.work_order_assignments o USING (company_id, branch_id, request_id)
            """), actor, requestId);
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.PlanWorkOrder });
        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new WorkOrderPlanRead(false, false, null);
        }

        var order = row.IsDBNull(2) ? null : new CentralWorkOrder(ServiceRequest.FormatTrackingNumber(requestId),
            row.GetInt32(2), row.GetString(3), (WorkPriority)row.GetInt32(4), row.GetInt32(5), row.GetFieldValue<DateTimeOffset>(6));
        return new WorkOrderPlanRead(true, !row.IsDBNull(1), order);
    }

    public async Task<WorkOrderHistoryRead> ReadHistoryAsync(DemoIntakeActor actor, int requestId, int limit, int? beforeRevision,
        CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $5) AS allowed)
            SELECT permission.allowed, r.request_id, page.revision, page.technician_id, page.technician_name,
                page.priority, page.staff_id, page.occurred_at
            FROM permission
            LEFT JOIN repairtwin_e1.service_requests r
                ON permission.allowed AND r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
            LEFT JOIN LATERAL (
                SELECT e.revision, e.technician_id, e.technician_name, e.priority, e.staff_id, e.occurred_at
                FROM repairtwin_e1.work_order_assignment_events e
                WHERE e.company_id = r.company_id AND e.branch_id = r.branch_id AND e.request_id = r.request_id
                    AND ($6 IS NULL OR e.revision < $6)
                ORDER BY e.revision DESC
                LIMIT $7
            ) page ON TRUE
            ORDER BY page.revision DESC NULLS LAST
            """), actor, requestId);
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadWorkOrderHistory });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)beforeRevision ?? DBNull.Value });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });

        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        var entries = new List<WorkOrderAssignmentEvent>(limit);
        while (await row.ReadAsync(cancellationToken))
        {
            if (!row.GetBoolean(0))
            {
                return new WorkOrderHistoryRead(false, null);
            }
            if (row.IsDBNull(1))
            {
                return new WorkOrderHistoryRead(true, null);
            }
            if (row.IsDBNull(2))
            {
                break;
            }
            if (entries.Count == limit)
            {
                return new WorkOrderHistoryRead(true, new WorkOrderHistoryPage(entries, entries[^1].Revision));
            }

            entries.Add(new WorkOrderAssignmentEvent(row.GetInt32(2), row.GetInt32(3), row.GetString(4),
                (WorkPriority)row.GetInt32(5), row.GetString(6), row.GetFieldValue<DateTimeOffset>(7)));
        }

        return new WorkOrderHistoryRead(true, new WorkOrderHistoryPage(entries, null));
    }

    public async Task<WorkOrderPlanResult> AssignAsync(DemoIntakeActor actor, int requestId, int expectedRevision, AssignWorkOrder plan,
        CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // A stable parent row serializes updates even when the first plan has yet to be created.
        await using var request = WithScope(new NpgsqlCommand("""
            SELECT r.request_id
            FROM repairtwin_e1.service_requests r
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR UPDATE OF r
            """, connection, transaction), actor, requestId);
        request.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.PlanWorkOrder });
        if (await request.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return new WorkOrderPlanResult(WorkOrderPlanOutcome.MissingRequest);
        }

        await using var revision = WithBranch(new NpgsqlCommand("""
            SELECT COALESCE((SELECT revision FROM repairtwin_e1.work_order_assignments
                    WHERE company_id = $1 AND branch_id = $2 AND request_id = $3), 0),
                EXISTS (SELECT 1 FROM repairtwin_e1.service_request_repairs p
                    WHERE p.company_id = $1 AND p.branch_id = $2 AND p.request_id = $3
                        AND NOT EXISTS (SELECT 1 FROM repairtwin_e1.service_request_reworks rework
                            JOIN repairtwin_e1.service_requests r USING (company_id, branch_id, request_id)
                            WHERE rework.company_id = p.company_id AND rework.branch_id = p.branch_id
                                AND rework.request_id = p.request_id AND rework.request_version = r.version)),
                EXISTS (SELECT 1 FROM repairtwin_e1.service_request_closures c
                    WHERE c.company_id = $1 AND c.branch_id = $2 AND c.request_id = $3)
            """, connection, transaction), actor);
        revision.Parameters.Add(new NpgsqlParameter { Value = requestId });
        await using (var row = await revision.ExecuteReaderAsync(cancellationToken))
        {
            await row.ReadAsync(cancellationToken);
            if (row.GetBoolean(2))
            {
                return new WorkOrderPlanResult(WorkOrderPlanOutcome.Closed);
            }
            if (row.GetBoolean(1))
            {
                return new WorkOrderPlanResult(WorkOrderPlanOutcome.RepairCompleted);
            }
            if (row.GetInt32(0) != expectedRevision)
            {
                return new WorkOrderPlanResult(WorkOrderPlanOutcome.Stale);
            }
        }

        await using var technician = WithBranch(new NpgsqlCommand("""
            SELECT t.display_name FROM repairtwin_e1.branch_technicians t
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id, staff_id)
            WHERE t.company_id = $1 AND t.branch_id = $2 AND t.technician_id = $4 AND m.active
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR SHARE OF m, t
            """, connection, transaction), actor);
        technician.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        technician.Parameters.Add(new NpgsqlParameter { Value = plan.TechnicianId });
        technician.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.PlanWorkOrder });
        if (await technician.ExecuteScalarAsync(cancellationToken) is not string technicianName)
        {
            return new WorkOrderPlanResult(WorkOrderPlanOutcome.MissingTechnician);
        }

        await using var write = WithScope(new NpgsqlCommand("""
            WITH updated AS (
                INSERT INTO repairtwin_e1.work_order_assignments AS current_plan
                    (company_id, branch_id, request_id, technician_id, technician_name, priority, revision, updated_by, updated_at)
                VALUES ($1, $2, $4, $5, $8, $6, 1, $3, $7)
                ON CONFLICT (company_id, branch_id, request_id) DO UPDATE SET technician_id = EXCLUDED.technician_id,
                    technician_name = EXCLUDED.technician_name, priority = EXCLUDED.priority, revision = current_plan.revision + 1,
                    updated_by = EXCLUDED.updated_by, updated_at = EXCLUDED.updated_at
                RETURNING revision
            )
            INSERT INTO repairtwin_e1.work_order_assignment_events
                (company_id, branch_id, request_id, revision, technician_id, technician_name, priority, staff_id, occurred_at)
            SELECT $1, $2, $4, revision, $5, $8, $6, $3, $7 FROM updated
            RETURNING revision, occurred_at
            """, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = plan.TechnicianId });
        write.Parameters.Add(new NpgsqlParameter { Value = (int)plan.Priority });
        write.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        write.Parameters.Add(new NpgsqlParameter { Value = technicianName });
        int nextRevision;
        DateTimeOffset updatedAt;
        await using (var row = await write.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("İş emri ataması ve denetim kaydı yazılamadı.");
            }
            nextRevision = row.GetInt32(0);
            updatedAt = row.GetFieldValue<DateTimeOffset>(1);
        }
        await transaction.CommitAsync(cancellationToken);

        return new WorkOrderPlanResult(WorkOrderPlanOutcome.Saved, new CentralWorkOrder(ServiceRequest.FormatTrackingNumber(requestId),
            plan.TechnicianId, technicianName, plan.Priority, nextRevision, updatedAt));
    }

    private static NpgsqlCommand WithScope(NpgsqlCommand query, DemoIntakeActor actor, int requestId)
    {
        WithBranch(query, actor);
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = requestId });
        return query;
    }

    private static NpgsqlCommand WithBranch(NpgsqlCommand query, DemoIntakeActor actor)
    {
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        return query;
    }
}
