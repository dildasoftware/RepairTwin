using Npgsql;
using NpgsqlTypes;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal enum QuoteWriteOutcome { Saved, MissingOrder, Forbidden, Stale, Closed, AwaitingDecision, AlreadyDecided, MissingQuote }
internal sealed record QuoteWriteResult(QuoteWriteOutcome Outcome, int? Version = null);
internal sealed record QuoteReadResult(bool Allowed, bool OrderExists, CentralQuote? Quote = null);

internal sealed class PostgreSqlWorkOrderQuotes(NpgsqlDataSource source, TimeProvider clock)
{
    public async Task<QuoteReadResult> ReadAsync(DemoIntakeActor actor, int requestId, int? version, CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $5) AS allowed)
            SELECT permission.allowed, w.request_id, q.quote_version, q.created_by, q.created_at,
                d.approved, d.channel, d.note, d.recorded_by, d.recorded_at,
                line.kind, line.description, line.quantity, line.unit_price_minor
            FROM permission
            LEFT JOIN repairtwin_e1.work_order_assignments w
                ON permission.allowed AND w.company_id = $1 AND w.branch_id = $2 AND w.request_id = $4
            LEFT JOIN LATERAL (
                SELECT sq.quote_version, sq.created_by, sq.created_at
                FROM repairtwin_e1.service_quotes sq
                WHERE sq.company_id = w.company_id AND sq.branch_id = w.branch_id AND sq.request_id = w.request_id
                    AND ($6 IS NULL OR sq.quote_version = $6)
                ORDER BY sq.quote_version DESC LIMIT 1
            ) q ON TRUE
            LEFT JOIN repairtwin_e1.service_quote_decisions d
                ON d.company_id = w.company_id AND d.branch_id = w.branch_id AND d.request_id = w.request_id
                AND d.quote_version = q.quote_version
            LEFT JOIN repairtwin_e1.service_quote_lines line
                ON line.company_id = w.company_id AND line.branch_id = w.branch_id AND line.request_id = w.request_id
                AND line.quote_version = q.quote_version
            ORDER BY line.line_no
            """), actor, requestId);
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadQuotes });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)version ?? DBNull.Value });
        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new QuoteReadResult(false, false);
        }
        if (row.IsDBNull(1) || row.IsDBNull(2))
        {
            return new QuoteReadResult(true, !row.IsDBNull(1));
        }

        var currentVersion = row.GetInt32(2);
        var createdBy = row.GetString(3);
        var createdAt = row.GetFieldValue<DateTimeOffset>(4);
        var decision = row.IsDBNull(5) ? null : new CentralQuoteDecision(row.GetBoolean(5), (CentralQuoteDecisionChannel)row.GetInt32(6),
            row.IsDBNull(7) ? null : row.GetString(7), row.IsDBNull(8) ? null : row.GetString(8), row.GetFieldValue<DateTimeOffset>(9));
        var lines = new List<CentralQuoteLine>();
        do
        {
            if (!row.IsDBNull(10))
            {
                lines.Add(new CentralQuoteLine((QuoteLineKind)row.GetInt32(10), row.GetString(11), row.GetInt32(12), row.GetInt64(13)));
            }
        }
        while (await row.ReadAsync(cancellationToken));

        return new QuoteReadResult(true, true, new CentralQuote(ServiceRequest.FormatTrackingNumber(requestId),
            currentVersion, createdBy, createdAt, lines, decision));
    }

    public async Task<QuoteWriteResult> SubmitAsync(DemoIntakeActor actor, int requestId, SubmitCentralQuote command,
        CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var state = await LockAndReadAsync(connection, transaction, actor, requestId, DemoBranchAccess.SubmitQuote, cancellationToken);
        if (state.Failure is { } failure)
        {
            return new QuoteWriteResult(failure);
        }
        if (state.LatestVersion != command.ExpectedLatestVersion)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Stale);
        }
        if (state.LatestVersion.HasValue && !state.Decided)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.AwaitingDecision);
        }

        var quote = ServiceQuote.Submit(requestId, (state.LatestVersion ?? 0) + 1, clock.GetUtcNow(), command.Lines);
        await using var insert = WithScope(new NpgsqlCommand("""
            WITH inserted AS (
                INSERT INTO repairtwin_e1.service_quotes (company_id, branch_id, request_id, quote_version, created_by, created_at)
                SELECT $1, $2, $4, $6, $3, $7 WHERE repairtwin_e1.has_branch_permission($1, $2, $3, $5)
                RETURNING quote_version
            )
            INSERT INTO repairtwin_e1.service_quote_lines
                (company_id, branch_id, request_id, quote_version, line_no, kind, description, quantity, unit_price_minor)
            SELECT $1, $2, $4, quote_version, line_no::integer, kind, description, quantity, unit_price_minor
            FROM inserted CROSS JOIN unnest($8::integer[], $9::text[], $10::integer[], $11::bigint[])
                WITH ORDINALITY AS lines(kind, description, quantity, unit_price_minor, line_no)
            """, connection, transaction), actor, requestId);
        insert.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.SubmitQuote });
        insert.Parameters.Add(new NpgsqlParameter { Value = quote.Version });
        insert.Parameters.Add(new NpgsqlParameter { Value = quote.CreatedAt });
        insert.Parameters.Add(new NpgsqlParameter { Value = quote.Lines.Select(line => (int)line.Kind).ToArray() });
        insert.Parameters.Add(new NpgsqlParameter { Value = quote.Lines.Select(line => line.Description).ToArray() });
        insert.Parameters.Add(new NpgsqlParameter { Value = quote.Lines.Select(line => line.Quantity).ToArray() });
        insert.Parameters.Add(new NpgsqlParameter { Value = quote.Lines.Select(line => line.UnitPriceMinor).ToArray() });
        var inserted = await insert.ExecuteNonQueryAsync(cancellationToken);
        if (inserted == 0)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Forbidden);
        }
        if (inserted != quote.Lines.Count)
        {
            throw new InvalidOperationException("Teklifin tüm kalemleri kaydedilemedi.");
        }

        await transaction.CommitAsync(cancellationToken);
        return new QuoteWriteResult(QuoteWriteOutcome.Saved, quote.Version);
    }

    public async Task<QuoteWriteResult> DecideAsync(DemoIntakeActor actor, int requestId, int quoteVersion,
        RecordCentralQuoteDecision command, CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var state = await LockAndReadAsync(connection, transaction, actor, requestId, DemoBranchAccess.DecideQuote, cancellationToken);
        if (state.Failure is { } failure)
        {
            return new QuoteWriteResult(failure);
        }
        if (state.LatestVersion is not int version)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.MissingQuote);
        }
        if (version != quoteVersion)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Stale);
        }
        if (state.Decided)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.AlreadyDecided);
        }

        var note = ServiceQuote.NormalizeDecisionNote(command.Note);
        var now = clock.GetUtcNow();
        if (now < state.CreatedAt)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Stale);
        }

        await using var insert = WithScope(new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.service_quote_decisions
                (company_id, branch_id, request_id, quote_version, approved, channel, note, recorded_by, recorded_at)
            SELECT $1, $2, $4, $6, $7, $8, $9, $3, $10 WHERE repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """, connection, transaction), actor, requestId);
        insert.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.DecideQuote });
        insert.Parameters.Add(new NpgsqlParameter { Value = quoteVersion });
        insert.Parameters.Add(new NpgsqlParameter { Value = command.Approved });
        insert.Parameters.Add(new NpgsqlParameter { Value = (int)command.Channel });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)note ?? DBNull.Value });
        insert.Parameters.Add(new NpgsqlParameter { Value = now });
        if (await insert.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Forbidden);
        }

        await transaction.CommitAsync(cancellationToken);
        return new QuoteWriteResult(QuoteWriteOutcome.Saved, quoteVersion);
    }

    /// <summary>
    /// Müşterinin takip bağlantısından verdiği karar. Yalnız en güncel ve kararı verilmemiş sürüme işlenir; aynı kararın
    /// tekrarı ikinci kayıt oluşturmaz ve <see cref="QuoteWriteOutcome.Saved"/> döner, farklı karar <c>AlreadyDecided</c> alır.
    /// </summary>
    public async Task<QuoteWriteResult> DecideByCustomerAsync(DemoIntakeActor reader, long trackingLinkId, int requestId, int quoteVersion,
        bool approved, CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var state = await LockAndReadAsync(connection, transaction, reader, requestId, permission: null, cancellationToken);
        if (state.Failure is { } failure)
        {
            return new QuoteWriteResult(failure);
        }
        if (state.LatestVersion is not int version)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.MissingQuote);
        }
        if (version != quoteVersion)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Stale);
        }
        if (state.Decided)
        {
            await using var existing = new NpgsqlCommand("""
                SELECT approved FROM repairtwin_e1.service_quote_decisions
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $3 AND quote_version = $4
                """, connection, transaction);
            existing.Parameters.Add(new NpgsqlParameter { Value = reader.CompanyId });
            existing.Parameters.Add(new NpgsqlParameter { Value = reader.BranchId });
            existing.Parameters.Add(new NpgsqlParameter { Value = requestId });
            existing.Parameters.Add(new NpgsqlParameter { Value = quoteVersion });
            return await existing.ExecuteScalarAsync(cancellationToken) is bool same && same == approved
                ? new QuoteWriteResult(QuoteWriteOutcome.Saved, quoteVersion)
                : new QuoteWriteResult(QuoteWriteOutcome.AlreadyDecided);
        }

        var now = clock.GetUtcNow();
        if (now < state.CreatedAt)
        {
            return new QuoteWriteResult(QuoteWriteOutcome.Stale);
        }

        await using var insert = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.service_quote_decisions
                (company_id, branch_id, request_id, quote_version, approved, channel, note, recorded_by, recorded_at, tracking_link_id)
            VALUES ($1, $2, $3, $4, $5, 4, NULL, NULL, $6, $7)
            """, connection, transaction);
        insert.Parameters.Add(new NpgsqlParameter { Value = reader.CompanyId });
        insert.Parameters.Add(new NpgsqlParameter { Value = reader.BranchId });
        insert.Parameters.Add(new NpgsqlParameter { Value = requestId });
        insert.Parameters.Add(new NpgsqlParameter { Value = quoteVersion });
        insert.Parameters.Add(new NpgsqlParameter { Value = approved });
        insert.Parameters.Add(new NpgsqlParameter { Value = now });
        insert.Parameters.Add(new NpgsqlParameter { Value = trackingLinkId });
        await insert.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new QuoteWriteResult(QuoteWriteOutcome.Saved, quoteVersion);
    }

    /// <summary>Takip bağlantısında gösterilecek güncel teklif; yetki kontrolü bağlantının kendisidir.</summary>
    public async Task<CentralQuote?> ReadLatestForCustomerAsync(DemoIntakeActor reader, int requestId, CancellationToken cancellationToken)
    {
        await using var query = new NpgsqlCommand("""
            SELECT q.quote_version, q.created_at, d.approved, d.channel, d.recorded_at, line.kind, line.description, line.quantity, line.unit_price_minor
            FROM (SELECT sq.* FROM repairtwin_e1.service_quotes sq
                  WHERE sq.company_id = $1 AND sq.branch_id = $2 AND sq.request_id = $3
                  ORDER BY sq.quote_version DESC LIMIT 1) q
            LEFT JOIN repairtwin_e1.service_quote_decisions d USING (company_id, branch_id, request_id, quote_version)
            JOIN repairtwin_e1.service_quote_lines line USING (company_id, branch_id, request_id, quote_version)
            ORDER BY line.line_no
            """);
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        query.Connection = connection;
        query.Parameters.Add(new NpgsqlParameter { Value = reader.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = reader.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = requestId });
        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken))
        {
            return null;
        }

        var version = row.GetInt32(0);
        var createdAt = row.GetFieldValue<DateTimeOffset>(1);
        var decision = row.IsDBNull(2) ? null : new CentralQuoteDecision(row.GetBoolean(2), (CentralQuoteDecisionChannel)row.GetInt32(3),
            null, null, row.GetFieldValue<DateTimeOffset>(4));
        var lines = new List<CentralQuoteLine>();
        do
        {
            lines.Add(new CentralQuoteLine((QuoteLineKind)row.GetInt32(5), row.GetString(6), row.GetInt32(7), row.GetInt64(8)));
        }
        while (await row.ReadAsync(cancellationToken));
        return new CentralQuote(ServiceRequest.FormatTrackingNumber(requestId), version, string.Empty, createdAt, lines, decision);
    }

    private static async Task<QuoteState> LockAndReadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        DemoIntakeActor actor, int requestId, string? permission, CancellationToken cancellationToken)
    {
        // permission boşsa karar müşterinin geçerli takip bağlantısıyla gelir; personel yetkisi aranmaz, kapsam aynıdır.
        await using var parent = WithScope(new NpgsqlCommand("""
            SELECT r.request_id FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND m.staff_id = $3 AND m.active AND ($5::text IS NULL OR repairtwin_e1.has_branch_permission($1, $2, $3, $5))
            FOR UPDATE OF r FOR SHARE OF m
            """, connection, transaction), actor, requestId);
        parent.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)permission ?? DBNull.Value });
        if (await parent.ExecuteScalarAsync(cancellationToken) is not int)
        {
            return new QuoteState(QuoteWriteOutcome.MissingOrder);
        }

        await using var current = WithScope(new NpgsqlCommand("""
            SELECT w.request_id, closed.request_id IS NOT NULL OR (rework.request_id IS NULL AND EXISTS (
                SELECT 1 FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
            )), q.quote_version, q.created_at, d.quote_version IS NOT NULL
            FROM repairtwin_e1.service_requests r
            LEFT JOIN repairtwin_e1.work_order_assignments w USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_closures closed USING (company_id, branch_id, request_id)
            LEFT JOIN repairtwin_e1.service_request_reworks rework
                ON rework.company_id = r.company_id AND rework.branch_id = r.branch_id AND rework.request_id = r.request_id
                AND rework.request_version = r.version
            LEFT JOIN LATERAL (
                SELECT sq.quote_version, sq.created_at FROM repairtwin_e1.service_quotes sq
                WHERE sq.company_id = r.company_id AND sq.branch_id = r.branch_id AND sq.request_id = r.request_id
                ORDER BY sq.quote_version DESC LIMIT 1
            ) q ON TRUE
            LEFT JOIN repairtwin_e1.service_quote_decisions d
                ON d.company_id = r.company_id AND d.branch_id = r.branch_id AND d.request_id = r.request_id
                AND d.quote_version = q.quote_version
            WHERE r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $4
                AND ($5::text IS NULL OR repairtwin_e1.has_branch_permission($1, $2, $3, $5))
            """, connection, transaction), actor, requestId);
        current.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)permission ?? DBNull.Value });
        await using var row = await current.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken))
        {
            return new QuoteState(QuoteWriteOutcome.Forbidden);
        }
        if (row.IsDBNull(0))
        {
            return new QuoteState(QuoteWriteOutcome.MissingOrder);
        }
        if (row.GetBoolean(1))
        {
            return new QuoteState(QuoteWriteOutcome.Closed);
        }

        return row.IsDBNull(2) ? new QuoteState() :
            new QuoteState(LatestVersion: row.GetInt32(2), CreatedAt: row.GetFieldValue<DateTimeOffset>(3), Decided: row.GetBoolean(4));
    }

    private static NpgsqlCommand WithScope(NpgsqlCommand query, DemoIntakeActor actor, int requestId)
    {
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = requestId });
        return query;
    }

    private sealed record QuoteState(QuoteWriteOutcome? Failure = null, int? LatestVersion = null, DateTimeOffset CreatedAt = default,
        bool Decided = false);
}
