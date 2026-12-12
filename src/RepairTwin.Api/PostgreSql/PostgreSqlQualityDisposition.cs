using Npgsql;

namespace RepairTwin.Api.PostgreSql;

internal enum QualityDispositionOutcome { Applied, MissingRequest, Forbidden, Stale, QualityRequired, AlreadyDelivered }

internal sealed record QualityDispositionResult(QualityDispositionOutcome Outcome, int? Version = null);

internal sealed class PostgreSqlQualityDisposition(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<QualityDispositionResult> ApplyAsync(DemoIntakeActor actor, int requestId, int expectedVersion, bool deliver,
        CancellationToken cancellationToken)
    {
        var permission = deliver ? DemoBranchAccess.Deliver : DemoBranchAccess.ReturnForRepair;
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var parent = WithScope(new NpgsqlCommand("""
            SELECT r.request_id FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND m.staff_id = $3 AND m.active AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            FOR UPDATE OF r FOR SHARE OF m
            """, connection, transaction), actor, requestId);
        parent.Parameters.Add(new NpgsqlParameter { Value = permission });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return new QualityDispositionResult(QualityDispositionOutcome.MissingRequest);
        }

        await using var state = WithScope(new NpgsqlCommand("""
            SELECT r.version, repair.request_version, q.passed, q.checked_at, delivery.request_id IS NOT NULL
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
        state.Parameters.Add(new NpgsqlParameter { Value = permission });
        var now = clock.GetUtcNow();
        int repairVersion;
        await using (var row = await state.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                return new QualityDispositionResult(QualityDispositionOutcome.Forbidden);
            }
            if (row.GetInt32(0) != expectedVersion)
            {
                return new QualityDispositionResult(QualityDispositionOutcome.Stale);
            }
            if (row.GetBoolean(4))
            {
                return new QualityDispositionResult(QualityDispositionOutcome.AlreadyDelivered);
            }
            if (row.IsDBNull(2) || row.GetBoolean(2) != deliver || row.GetFieldValue<DateTimeOffset>(3) > now || row.GetInt32(1) != expectedVersion)
            {
                return new QualityDispositionResult(QualityDispositionOutcome.QualityRequired);
            }

            repairVersion = row.GetInt32(1);
        }

        var insert = deliver ? """
            INSERT INTO repairtwin_e1.service_request_deliveries
                (company_id, branch_id, request_id, request_version, repair_version, delivered_by, delivered_at)
            SELECT $1, $2, $4, version, $5, $3, $6 FROM advanced RETURNING request_version
            """ : """
            INSERT INTO repairtwin_e1.service_request_reworks
                (company_id, branch_id, request_id, request_version, repair_version, returned_by, returned_at)
            SELECT $1, $2, $4, version, $5, $3, $6 FROM advanced RETURNING request_version
            """;
        await using var write = WithScope(new NpgsqlCommand("""
            WITH advanced AS (
                UPDATE repairtwin_e1.service_requests SET version = version + 1
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $4
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $7)
                RETURNING version
            )
            """ + "\n" + insert, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = repairVersion });
        write.Parameters.Add(new NpgsqlParameter { Value = now });
        write.Parameters.Add(new NpgsqlParameter { Value = permission });
        if (await write.ExecuteScalarAsync(cancellationToken) is not int version)
        {
            return new QualityDispositionResult(QualityDispositionOutcome.Forbidden);
        }

        await transaction.CommitAsync(cancellationToken);
        return new QualityDispositionResult(QualityDispositionOutcome.Applied, version);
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
