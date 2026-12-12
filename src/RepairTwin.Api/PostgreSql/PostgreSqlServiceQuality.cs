using Npgsql;
using NpgsqlTypes;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal enum QualityOutcome { Saved, Found, MissingRequest, Forbidden, NotRepaired, StaleRepair, AlreadyRecorded }

internal sealed record QualityReadResult(QualityOutcome Status, CentralQualityCheck? View = null);
internal sealed record QualityHistoryReadResult(QualityOutcome Status, CentralQualityHistoryPage? Page = null);

internal sealed class PostgreSqlServiceQuality(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<QualityReadResult> ReadAsync(DemoIntakeActor actor, int requestId, CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $5) AS allowed,
                repairtwin_e1.has_branch_permission($1, $2, $3, $6) AS can_record)
            SELECT permission.allowed, r.request_id, repair.request_version,
                permission.can_record AND repair.completed_by <> $3 AND q.checked_by IS NULL,
                q.checked_by, q.checked_at, q.passed, q.note, item.kind, item.label, item.passed
            FROM permission
            LEFT JOIN repairtwin_e1.service_requests r
                ON permission.allowed AND r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
            LEFT JOIN LATERAL (
                SELECT p.request_version, p.completed_by FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                ORDER BY p.request_version DESC LIMIT 1
            ) repair ON TRUE
            LEFT JOIN repairtwin_e1.service_quality_checks q ON q.company_id = r.company_id AND q.branch_id = r.branch_id
                AND q.request_id = r.request_id AND q.repair_version = repair.request_version
            LEFT JOIN repairtwin_e1.service_quality_check_items item
                ON item.company_id = q.company_id AND item.branch_id = q.branch_id AND item.request_id = q.request_id
                AND item.repair_version = q.repair_version
            ORDER BY item.kind
            """), actor, requestId);
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadQuality });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.RecordQuality });
        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new QualityReadResult(QualityOutcome.Forbidden);
        }
        if (row.IsDBNull(1))
        {
            return new QualityReadResult(QualityOutcome.MissingRequest);
        }
        if (row.IsDBNull(2))
        {
            return new QualityReadResult(QualityOutcome.NotRepaired);
        }

        var repairVersion = row.GetInt32(2);
        var canRecord = row.GetBoolean(3);
        CentralQualityResult? result = null;
        if (!row.IsDBNull(4))
        {
            var staff = row.GetString(4);
            var time = row.GetFieldValue<DateTimeOffset>(5);
            var passed = row.GetBoolean(6);
            var note = row.IsDBNull(7) ? null : row.GetString(7);
            var items = new List<CentralQualityItem>();
            do
            {
                if (!row.IsDBNull(8))
                {
                    items.Add(new CentralQualityItem((QualityTestKind)row.GetInt32(8), row.GetString(9), row.GetBoolean(10)));
                }
            }
            while (await row.ReadAsync(cancellationToken));
            result = new CentralQualityResult(staff, time, passed, note, items);
        }

        return new QualityReadResult(QualityOutcome.Found, new CentralQualityCheck(ServiceRequest.FormatTrackingNumber(requestId),
            repairVersion, canRecord, QualityChecklist.For(null), result));
    }

    public async Task<QualityHistoryReadResult> ReadHistoryAsync(DemoIntakeActor actor, int requestId, int limit,
        int? beforeRepairVersion, CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $5) AS allowed)
            SELECT permission.allowed, r.request_id, page.repair_version, page.checked_by, page.checked_at,
                page.passed, page.note, item.kind, item.label, item.passed
            FROM permission
            LEFT JOIN repairtwin_e1.service_requests r
                ON permission.allowed AND r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
            LEFT JOIN LATERAL (
                SELECT q.repair_version, q.checked_by, q.checked_at, q.passed, q.note
                FROM repairtwin_e1.service_quality_checks q
                WHERE q.company_id = r.company_id AND q.branch_id = r.branch_id AND q.request_id = r.request_id
                    AND ($6 IS NULL OR q.repair_version < $6)
                ORDER BY q.repair_version DESC
                LIMIT $7
            ) page ON TRUE
            LEFT JOIN repairtwin_e1.service_quality_check_items item
                ON item.company_id = r.company_id AND item.branch_id = r.branch_id AND item.request_id = r.request_id
                AND item.repair_version = page.repair_version
            ORDER BY page.repair_version DESC NULLS LAST, item.kind
            """), actor, requestId);
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadQuality });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)beforeRepairVersion ?? DBNull.Value });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });

        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new QualityHistoryReadResult(QualityOutcome.Forbidden);
        }
        if (row.IsDBNull(1))
        {
            return new QualityHistoryReadResult(QualityOutcome.MissingRequest);
        }

        var entries = new List<CentralQualityHistoryEntry>(limit);
        var hasRow = !row.IsDBNull(2);
        while (hasRow && entries.Count < limit)
        {
            var version = row.GetInt32(2);
            var items = new List<CentralQualityItem>();
            var result = new CentralQualityResult(row.GetString(3), row.GetFieldValue<DateTimeOffset>(4), row.GetBoolean(5),
                row.IsDBNull(6) ? null : row.GetString(6), items);
            do
            {
                if (!row.IsDBNull(7))
                {
                    items.Add(new CentralQualityItem((QualityTestKind)row.GetInt32(7), row.GetString(8), row.GetBoolean(9)));
                }
                hasRow = await row.ReadAsync(cancellationToken);
            }
            while (hasRow && row.GetInt32(2) == version);

            entries.Add(new CentralQualityHistoryEntry(version, result));
        }

        var cursor = hasRow ? entries[^1].RepairVersion : (int?)null;
        return new QualityHistoryReadResult(QualityOutcome.Found, new CentralQualityHistoryPage(entries, cursor));
    }

    public async Task<QualityOutcome> RecordAsync(DemoIntakeActor actor, int requestId, int expectedRepairVersion,
        (bool Passed, string? Note, IReadOnlyList<QualityCheckItem> Items) evaluation, CancellationToken cancellationToken)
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
        parent.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.RecordQuality });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return QualityOutcome.MissingRequest;
        }

        await using var state = WithScope(new NpgsqlCommand("""
            SELECT p.request_version, p.completed_by = $3, p.completed_at, q.request_id IS NOT NULL
            FROM repairtwin_e1.service_request_repairs p
            LEFT JOIN repairtwin_e1.service_quality_checks q
                ON q.company_id = p.company_id AND q.branch_id = p.branch_id AND q.request_id = p.request_id
                AND q.repair_version = p.request_version
            WHERE p.company_id = $1 AND p.branch_id = $2 AND p.request_id = $4
            ORDER BY p.request_version DESC LIMIT 1
            """, connection, transaction), actor, requestId);
        var checkedAt = clock.GetUtcNow();
        await using (var row = await state.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken) || row.GetFieldValue<DateTimeOffset>(2) > checkedAt)
            {
                return QualityOutcome.NotRepaired;
            }
            if (row.GetBoolean(1))
            {
                return QualityOutcome.Forbidden;
            }
            if (row.GetInt32(0) != expectedRepairVersion)
            {
                return QualityOutcome.StaleRepair;
            }
            if (row.GetBoolean(3))
            {
                return QualityOutcome.AlreadyRecorded;
            }
        }

        await using var write = WithScope(new NpgsqlCommand("""
            WITH recorded AS (
                INSERT INTO repairtwin_e1.service_quality_checks
                    (company_id, branch_id, request_id, repair_version, checked_by, checked_at, passed, note)
                SELECT $1, $2, $4, $5, $3, $6, $7, $8
                WHERE repairtwin_e1.has_branch_permission($1, $2, $3, $12)
                RETURNING company_id, branch_id, request_id, repair_version
            )
            INSERT INTO repairtwin_e1.service_quality_check_items (company_id, branch_id, request_id, repair_version, kind, label, passed)
            SELECT company_id, branch_id, request_id, repair_version, item.kind, item.label, item.passed
            FROM recorded CROSS JOIN unnest($9, $10, $11) AS item(kind, label, passed)
            """, connection, transaction), actor, requestId);
        write.Parameters.Add(new NpgsqlParameter { Value = expectedRepairVersion });
        write.Parameters.Add(new NpgsqlParameter { Value = checkedAt });
        write.Parameters.Add(new NpgsqlParameter { Value = evaluation.Passed });
        write.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)evaluation.Note ?? DBNull.Value });
        write.Parameters.Add(new NpgsqlParameter { Value = evaluation.Items.Select(item => (int)item.Kind).ToArray() });
        write.Parameters.Add(new NpgsqlParameter { Value = evaluation.Items.Select(item => item.Label).ToArray() });
        write.Parameters.Add(new NpgsqlParameter { Value = evaluation.Items.Select(item => item.Passed).ToArray() });
        write.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.RecordQuality });
        if (await write.ExecuteNonQueryAsync(cancellationToken) != evaluation.Items.Count)
        {
            return QualityOutcome.Forbidden;
        }

        await transaction.CommitAsync(cancellationToken);
        return QualityOutcome.Saved;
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
