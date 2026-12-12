using Npgsql;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal enum ServiceClosureOutcome { Closed, MissingRequest, Forbidden, Stale, InvalidTransition }
internal sealed record ServiceClosureResult(ServiceClosureOutcome Outcome, int? Version = null);

internal sealed class PostgreSqlServiceClosure(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<ServiceClosureResult> CloseAsync(DemoIntakeActor actor, int requestId, int expectedVersion,
        ServiceStatus outcome, string reason, CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var parent = WithScope(new NpgsqlCommand("""
            SELECT r.version FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND m.staff_id = $3 AND m.active AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR UPDATE OF r FOR SHARE OF m
            """, connection, transaction), actor, requestId);
        parent.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CloseIntake });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int version)
        {
            return new ServiceClosureResult(ServiceClosureOutcome.MissingRequest);
        }
        if (version != expectedVersion)
        {
            return new ServiceClosureResult(ServiceClosureOutcome.Stale);
        }

        var now = clock.GetUtcNow();
        await using var state = WithScope(new NpgsqlCommand("""
            SELECT closed.outcome, delivered.request_id IS NOT NULL, rework.request_id IS NOT NULL,
                repaired.request_id IS NOT NULL, inspected.request_id IS NOT NULL,
                GREATEST(r.received_at, inspected.started_at, repaired.completed_at, rework.returned_at)
            FROM repairtwin_e1.service_requests r
            LEFT JOIN repairtwin_e1.service_request_closures closed USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_deliveries delivered USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_inspections inspected USING (company_id, branch_id, request_id)
            LEFT JOIN LATERAL (
                SELECT p.request_id, p.completed_at FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                ORDER BY p.request_version DESC LIMIT 1
            ) repaired ON TRUE
            LEFT JOIN repairtwin_e1.service_request_reworks rework
                ON rework.company_id = r.company_id AND rework.branch_id = r.branch_id AND rework.request_id = r.request_id
                AND rework.request_version = r.version
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """, connection, transaction), actor, requestId);
        state.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CloseIntake });
        await using (var row = await state.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                return new ServiceClosureResult(ServiceClosureOutcome.Forbidden);
            }

            var status = !row.IsDBNull(0) ? (ServiceStatus)row.GetInt32(0) :
                row.GetBoolean(1) ? ServiceStatus.Delivered : row.GetBoolean(2) ? ServiceStatus.Rework :
                row.GetBoolean(3) ? ServiceStatus.Repaired : row.GetBoolean(4) ? ServiceStatus.UnderInspection : ServiceStatus.Received;
            if (!ServiceRequest.CanCloseTo(status, outcome) || row.GetFieldValue<DateTimeOffset>(5) > now)
            {
                return new ServiceClosureResult(ServiceClosureOutcome.InvalidTransition);
            }
        }

        await using var write = WithScope(new NpgsqlCommand("""
            WITH advanced AS (
                UPDATE repairtwin_e1.service_requests SET version = version + 1
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $4
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $8)
                RETURNING version
            )
            INSERT INTO repairtwin_e1.service_request_closures
                (company_id, branch_id, request_id, request_version, outcome, reason, closed_by, closed_at)
            SELECT $1, $2, $4, version, $5, $6, $3, $7 FROM advanced
            RETURNING request_version
            """, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = (int)outcome });
        write.Parameters.Add(new NpgsqlParameter { Value = reason });
        write.Parameters.Add(new NpgsqlParameter { Value = now });
        write.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CloseIntake });
        if (await write.ExecuteScalarAsync(cancellationToken) is not int closedVersion)
        {
            return new ServiceClosureResult(ServiceClosureOutcome.Forbidden);
        }

        await ReleaseReservationsAsync(connection, transaction, actor, requestId, closedVersion, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ServiceClosureResult(ServiceClosureOutcome.Closed, closedVersion);
    }

    private static async Task ReleaseReservationsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        DemoIntakeActor actor, int requestId, int version, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Closures for different work orders can share stock rows. Acquire them in warehouse and part order.
        await using var lockStock = new NpgsqlCommand("""
            SELECT s.part_id
            FROM repairtwin_e1.work_order_part_allocations a
            JOIN repairtwin_e1.warehouse_stock s USING (company_id, branch_id, warehouse_id, part_id)
            WHERE a.company_id = $1 AND a.branch_id = $2 AND a.request_id = $3 AND a.reserved > 0
            ORDER BY s.warehouse_id, s.part_id
            FOR UPDATE OF s
            """, connection, transaction);
        lockStock.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        lockStock.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        lockStock.Parameters.Add(new NpgsqlParameter { Value = requestId });
        var expected = 0;
        await using (var row = await lockStock.ExecuteReaderAsync(cancellationToken))
        {
            while (await row.ReadAsync(cancellationToken))
            {
                expected++;
            }
        }
        if (expected == 0)
        {
            return;
        }

        await using var release = WithScope(new NpgsqlCommand("""
            WITH pending AS MATERIALIZED (
                SELECT warehouse_id, part_id, reserved FROM repairtwin_e1.work_order_part_allocations
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $4 AND reserved > 0
            ), balances AS (
                UPDATE repairtwin_e1.warehouse_stock s SET reserved = s.reserved - p.reserved
                FROM pending p
                WHERE s.company_id = $1 AND s.branch_id = $2 AND s.warehouse_id = p.warehouse_id AND s.part_id = p.part_id
                RETURNING p.warehouse_id, p.part_id, p.reserved
            ), allocations AS (
                UPDATE repairtwin_e1.work_order_part_allocations a SET reserved = 0
                FROM balances b
                WHERE a.company_id = $1 AND a.branch_id = $2 AND a.request_id = $4 AND a.warehouse_id = b.warehouse_id AND a.part_id = b.part_id
                RETURNING b.warehouse_id, b.part_id, b.reserved
            ), movements AS (
                INSERT INTO repairtwin_e1.work_order_part_movements
                    (company_id, branch_id, request_id, operation_id, request_version, warehouse_id, part_id, kind, quantity, staff_id, occurred_at)
                SELECT $1, $2, $4, gen_random_uuid(), $5, warehouse_id, part_id, $6, reserved, $3, $7 FROM allocations
                RETURNING operation_id
            )
            SELECT count(*) FROM movements
            """, connection, transaction), actor, requestId);
        release.Parameters.Add(new NpgsqlParameter { Value = version });
        release.Parameters.Add(new NpgsqlParameter { Value = (int)PartMovementKind.Release });
        release.Parameters.Add(new NpgsqlParameter { Value = now });
        if (await release.ExecuteScalarAsync(cancellationToken) is not long count || count != expected)
        {
            throw new InvalidOperationException("Servis kapanışında bütün parça rezervasyonları çözülemedi.");
        }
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
