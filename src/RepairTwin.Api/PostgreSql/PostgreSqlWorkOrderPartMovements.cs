using Npgsql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal enum PartMovementOutcome { Recorded, MissingRequest, Forbidden, Stale, WorkNotOpen, ConflictingOperation, InsufficientStock, QuoteApprovalRequired }

internal sealed class PostgreSqlWorkOrderPartMovements(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<PartMovementOutcome> RecordAsync(DemoIntakeActor actor, int requestId, int expectedVersion, RecordCentralPartMovement movement,
        CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // Repair completion and stock movements lock the same service request before reading its state.
        await using var parent = WithScope(new NpgsqlCommand("""
            SELECT r.request_id
            FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND m.staff_id = $3 AND m.active AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR UPDATE OF r FOR SHARE OF m
            """, connection, transaction), actor, requestId);
        parent.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.AllocateInventory });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return PartMovementOutcome.MissingRequest;
        }

        await using var state = WithScope(new NpgsqlCommand("""
            SELECT closed.request_id IS NULL AND w.request_id IS NOT NULL
                AND (b.request_id IS NOT NULL OR (i.request_id IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
            ))),
                old.staff_id, old.warehouse_id, old.part_id, old.kind, old.quantity, old.request_version, r.version,
                repairtwin_e1.has_unapproved_latest_quote(r.company_id, r.branch_id, r.request_id)
            FROM repairtwin_e1.service_requests r
            LEFT JOIN repairtwin_e1.work_order_assignments w USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_inspections i USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_closures closed USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_reworks b
                ON b.company_id = r.company_id AND b.branch_id = r.branch_id AND b.request_id = r.request_id AND b.request_version = r.version
            LEFT JOIN repairtwin_e1.work_order_part_movements old
                ON old.company_id = r.company_id AND old.branch_id = r.branch_id AND old.request_id = r.request_id AND old.operation_id = $5
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $6)
            """, connection, transaction), actor, requestId);
        state.Parameters.Add(new NpgsqlParameter { Value = movement.OperationId });
        state.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.AllocateInventory });
        await using (var row = await state.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                return PartMovementOutcome.Forbidden;
            }
            if (!row.IsDBNull(1))
            {
                return row.GetString(1) == actor.StaffId && row.GetInt32(2) == movement.WarehouseId &&
                    row.GetInt32(3) == movement.PartId && row.GetInt32(4) == (int)movement.Kind && row.GetInt32(5) == movement.Quantity &&
                    row.GetInt32(6) == expectedVersion
                    ? PartMovementOutcome.Recorded : PartMovementOutcome.ConflictingOperation;
            }
            if (row.GetInt32(7) != expectedVersion)
            {
                return PartMovementOutcome.Stale;
            }
            if (row.IsDBNull(0) || !row.GetBoolean(0))
            {
                return PartMovementOutcome.WorkNotOpen;
            }
            if (movement.Kind == PartMovementKind.Consumption && row.GetBoolean(8))
            {
                return PartMovementOutcome.QuoteApprovalRequired;
            }
        }

        var reserving = movement.Kind == PartMovementKind.Reservation;
        var consumed = movement.Kind == PartMovementKind.Consumption ? movement.Quantity : 0;
        var delta = reserving ? movement.Quantity : -movement.Quantity;
        await using var write = WithScope(new NpgsqlCommand("""
            WITH allocation AS (
                SELECT COALESCE(old.reserved, 0) + $7 AS reserved, COALESCE(old.used, 0) + $8 AS used
                FROM (SELECT 1) present
                LEFT JOIN repairtwin_e1.work_order_part_allocations old
                    ON old.company_id = $1 AND old.branch_id = $2 AND old.request_id = $4
                    AND old.warehouse_id = $5 AND old.part_id = $6
            ), balance AS (
                UPDATE repairtwin_e1.warehouse_stock s
                SET reserved = s.reserved + $7, on_hand = s.on_hand - $8
                FROM allocation a
                WHERE s.company_id = $1 AND s.branch_id = $2 AND s.warehouse_id = $5 AND s.part_id = $6
                    AND a.reserved BETWEEN 0 AND 1000000 AND a.used BETWEEN 0 AND 1000000
                    AND s.reserved + $7 BETWEEN 0 AND s.on_hand - $8
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $13)
                RETURNING a.reserved, a.used
            ), applied AS (
                INSERT INTO repairtwin_e1.work_order_part_allocations
                    (company_id, branch_id, request_id, warehouse_id, part_id, reserved, used)
                SELECT $1, $2, $4, $5, $6, reserved, used FROM balance
                ON CONFLICT (company_id, branch_id, request_id, warehouse_id, part_id)
                DO UPDATE SET reserved = EXCLUDED.reserved, used = EXCLUDED.used
                RETURNING request_id
            )
            INSERT INTO repairtwin_e1.work_order_part_movements
                (company_id, branch_id, request_id, operation_id, request_version, warehouse_id, part_id, kind, quantity, staff_id, occurred_at)
            SELECT $1, $2, request_id, $9, $14, $5, $6, $10, $11, $3, $12 FROM applied
            RETURNING operation_id
            """, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = movement.WarehouseId });
        write.Parameters.Add(new NpgsqlParameter { Value = movement.PartId });
        write.Parameters.Add(new NpgsqlParameter { Value = delta });
        write.Parameters.Add(new NpgsqlParameter { Value = consumed });
        write.Parameters.Add(new NpgsqlParameter { Value = movement.OperationId });
        write.Parameters.Add(new NpgsqlParameter { Value = (int)movement.Kind });
        write.Parameters.Add(new NpgsqlParameter { Value = movement.Quantity });
        write.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        write.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.AllocateInventory });
        write.Parameters.Add(new NpgsqlParameter { Value = expectedVersion });
        if (await write.ExecuteScalarAsync(cancellationToken) is not Guid)
        {
            return PartMovementOutcome.InsufficientStock;
        }

        await transaction.CommitAsync(cancellationToken);
        return PartMovementOutcome.Recorded;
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
