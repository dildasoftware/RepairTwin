using Npgsql;

namespace RepairTwin.Api.PostgreSql;

internal enum RepairCompletionOutcome { Completed, MissingRequest, Forbidden, Stale, NotReady, PendingPartReservations, QuoteApprovalRequired }

internal sealed record RepairCompletionResult(RepairCompletionOutcome Outcome, int? Version = null);

internal sealed class PostgreSqlRepairCompletion(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<RepairCompletionResult> CompleteAsync(DemoIntakeActor actor, int requestId, int expectedVersion,
        string repairNote, CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // Work order assignment also locks the parent. Read the current assignment after obtaining this lock.
        await using var parent = WithScope(new NpgsqlCommand("""
            SELECT r.request_id FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND m.staff_id = $3 AND m.active AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR UPDATE OF r FOR SHARE OF m
            """, connection, transaction), actor, requestId);
        parent.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CompleteRepair });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return new RepairCompletionResult(RepairCompletionOutcome.MissingRequest);
        }

        await using var state = WithScope(new NpgsqlCommand("""
            SELECT r.version, COALESCE(rework.returned_at, i.started_at), w.revision, COALESCE(t.staff_id = $3, false), EXISTS (
                SELECT 1 FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                    AND rework.request_id IS NULL
            ), EXISTS (
                SELECT 1 FROM repairtwin_e1.work_order_part_allocations a
                WHERE a.company_id = r.company_id AND a.branch_id = r.branch_id AND a.request_id = r.request_id AND a.reserved > 0
            ), EXISTS (
                SELECT 1 FROM repairtwin_e1.service_request_closures c
                WHERE c.company_id = r.company_id AND c.branch_id = r.branch_id AND c.request_id = r.request_id
            ), repairtwin_e1.has_unapproved_latest_quote(r.company_id, r.branch_id, r.request_id)
            FROM repairtwin_e1.service_requests r
            LEFT JOIN repairtwin_e1.service_request_inspections i USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.work_order_assignments w USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_reworks rework ON rework.company_id = r.company_id AND rework.branch_id = r.branch_id
                AND rework.request_id = r.request_id AND rework.request_version = r.version
            LEFT JOIN repairtwin_e1.branch_technicians t
                ON t.company_id = w.company_id AND t.branch_id = w.branch_id AND t.technician_id = w.technician_id
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
            """, connection, transaction), actor, requestId);
        var now = clock.GetUtcNow();
        int assignmentRevision;
        await using (var row = await state.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                return new RepairCompletionResult(RepairCompletionOutcome.MissingRequest);
            }
            if (!row.GetBoolean(3))
            {
                return new RepairCompletionResult(RepairCompletionOutcome.Forbidden);
            }
            if (row.GetInt32(0) != expectedVersion)
            {
                return new RepairCompletionResult(RepairCompletionOutcome.Stale);
            }
            if (row.IsDBNull(1) || row.GetFieldValue<DateTimeOffset>(1) > now || row.GetBoolean(4) || row.GetBoolean(6))
            {
                return new RepairCompletionResult(RepairCompletionOutcome.NotReady);
            }
            if (row.GetBoolean(5))
            {
                return new RepairCompletionResult(RepairCompletionOutcome.PendingPartReservations);
            }
            if (row.GetBoolean(7))
            {
                return new RepairCompletionResult(RepairCompletionOutcome.QuoteApprovalRequired);
            }
            assignmentRevision = row.GetInt32(2);
        }

        await using var write = WithScope(new NpgsqlCommand("""
            WITH advanced AS (
                UPDATE repairtwin_e1.service_requests SET version = version + 1
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $4
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $8)
                RETURNING version
            )
            INSERT INTO repairtwin_e1.service_request_repairs
                (company_id, branch_id, request_id, request_version, completed_by, repair_note, completed_at, work_order_revision)
            SELECT $1, $2, $4, version, $3, $5, $6, $7 FROM advanced
            RETURNING request_version
            """, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = repairNote });
        write.Parameters.Add(new NpgsqlParameter { Value = now });
        write.Parameters.Add(new NpgsqlParameter { Value = assignmentRevision });
        write.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CompleteRepair });
        if (await write.ExecuteScalarAsync(cancellationToken) is not int version)
        {
            return new RepairCompletionResult(RepairCompletionOutcome.Forbidden);
        }

        await transaction.CommitAsync(cancellationToken);
        return new RepairCompletionResult(RepairCompletionOutcome.Completed, version);
    }

    private static NpgsqlCommand WithScope(NpgsqlCommand query, DemoIntakeActor actor, int requestId)
    {
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = requestId });
        return query;
    }
}
