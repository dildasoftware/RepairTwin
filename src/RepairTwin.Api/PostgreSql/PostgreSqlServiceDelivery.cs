using Npgsql;

namespace RepairTwin.Api.PostgreSql;

internal enum ServiceDeliveryOutcome { Delivered, MissingRequest, Forbidden, Stale, QualityRequired, AlreadyDelivered }

internal sealed record ServiceDeliveryResult(ServiceDeliveryOutcome Outcome, int? Version = null);

internal sealed class PostgreSqlServiceDelivery(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<ServiceDeliveryResult> DeliverAsync(DemoIntakeActor actor, int requestId, int expectedVersion,
        CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var parent = WithScope(new NpgsqlCommand("""
            SELECT r.request_id FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND m.staff_id = $3 AND m.active AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR UPDATE OF r FOR SHARE OF m
            """, connection, transaction), actor, requestId);
        parent.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.Deliver });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return new ServiceDeliveryResult(ServiceDeliveryOutcome.MissingRequest);
        }

        await using var state = WithScope(new NpgsqlCommand("""
            SELECT r.version, repair.request_version, COALESCE(q.passed, false), q.checked_at, delivery.request_id IS NOT NULL
            FROM repairtwin_e1.service_requests r
            LEFT JOIN LATERAL (
                SELECT p.request_version FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                ORDER BY p.request_version DESC LIMIT 1
            ) repair ON TRUE
            LEFT JOIN repairtwin_e1.service_quality_checks q ON q.company_id = r.company_id AND q.branch_id = r.branch_id
                AND q.request_id = r.request_id AND q.repair_version = repair.request_version
            LEFT JOIN repairtwin_e1.service_request_deliveries delivery
                ON delivery.company_id = r.company_id AND delivery.branch_id = r.branch_id AND delivery.request_id = r.request_id
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """, connection, transaction), actor, requestId);
        state.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.Deliver });
        var now = clock.GetUtcNow();
        int repairVersion;
        await using (var row = await state.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                return new ServiceDeliveryResult(ServiceDeliveryOutcome.Forbidden);
            }
            if (row.GetInt32(0) != expectedVersion)
            {
                return new ServiceDeliveryResult(ServiceDeliveryOutcome.Stale);
            }
            if (row.GetBoolean(4))
            {
                return new ServiceDeliveryResult(ServiceDeliveryOutcome.AlreadyDelivered);
            }
            if (!row.GetBoolean(2) || row.GetFieldValue<DateTimeOffset>(3) > now || row.GetInt32(1) != expectedVersion)
            {
                return new ServiceDeliveryResult(ServiceDeliveryOutcome.QualityRequired);
            }

            repairVersion = row.GetInt32(1);
        }

        await using var write = WithScope(new NpgsqlCommand("""
            WITH delivered AS (
                UPDATE repairtwin_e1.service_requests SET version = version + 1
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $4
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $7)
                RETURNING version
            )
            INSERT INTO repairtwin_e1.service_request_deliveries
                (company_id, branch_id, request_id, request_version, repair_version, delivered_by, delivered_at)
            SELECT $1, $2, $4, version, $5, $3, $6 FROM delivered
            RETURNING request_version
            """, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = repairVersion });
        write.Parameters.Add(new NpgsqlParameter { Value = now });
        write.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.Deliver });
        if (await write.ExecuteScalarAsync(cancellationToken) is not int version)
        {
            return new ServiceDeliveryResult(ServiceDeliveryOutcome.Forbidden);
        }

        await transaction.CommitAsync(cancellationToken);
        return new ServiceDeliveryResult(ServiceDeliveryOutcome.Delivered, version);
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
