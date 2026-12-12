using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal sealed class PostgreSqlDemoBranchIntake(NpgsqlDataSource source, TimeProvider clock) : IDemoBranchIntake
{
    public async Task<bool> HasAccessAsync(DemoIntakeActor actor, CancellationToken cancellationToken)
    {
        await using var sql = WithActor(source.CreateCommand("""
            SELECT EXISTS (SELECT 1 FROM repairtwin_e1.staff_memberships
                WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3 AND active)
            """), actor);
        return await sql.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task<bool> HasPermissionAsync(DemoIntakeActor actor, string permission, CancellationToken cancellationToken)
    {
        await using var sql = WithActor(source.CreateCommand("SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4)"), actor);
        sql.Parameters.Add(new NpgsqlParameter { Value = permission });
        return await sql.ExecuteScalarAsync(cancellationToken) is true;
    }

    public Task<string> RegisterAsync(DemoIntakeActor actor, RegisterServiceRequest command, CancellationToken cancellationToken) =>
        RegisterAsync(actor, command, null, cancellationToken);

    public async Task<string> RegisterAsync(DemoIntakeActor actor, RegisterServiceRequest command, string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        byte[]? payloadHash = null;
        if (idempotencyKey is not null)
        {
            payloadHash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command));
            var replayId = await FindReplayAsync(connection, transaction, actor, idempotencyKey, payloadHash, cancellationToken);
            if (replayId is int existingId)
            {
                await transaction.CommitAsync(cancellationToken);
                return ServiceRequest.FormatTrackingNumber(existingId);
            }
        }

        var request = ServiceRequest.Receive(command.DeviceId, command.FaultDescription, clock.GetUtcNow(), command.Condition);
        await using var sql = WithActor(new NpgsqlCommand("""
            WITH authorized_membership AS (
                SELECT company_id, branch_id, staff_id
                FROM repairtwin_e1.staff_memberships
                WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3 AND active
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $10)
                FOR SHARE
            )
            INSERT INTO repairtwin_e1.service_requests
                (company_id, branch_id, received_by_staff_id, device_id, fault_description, received_at, appearance, accessories, condition_note)
            SELECT m.company_id, m.branch_id, m.staff_id, d.device_id, $5, $6, $7, $8, $9
            FROM authorized_membership m
            JOIN repairtwin_e1.devices d USING (company_id, branch_id)
            WHERE d.device_id = $4
            RETURNING request_id
            """, connection, transaction), actor);
        sql.Parameters.Add(new NpgsqlParameter { Value = request.DeviceId });
        sql.Parameters.Add(new NpgsqlParameter { Value = request.FaultDescription });
        sql.Parameters.Add(new NpgsqlParameter { Value = request.ReceivedAt });
        var condition = request.IntakeCondition;
        sql.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer,
            Value = condition is null ? DBNull.Value : (int)condition.Appearance });
        sql.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text,
            Value = (object?)condition?.Accessories ?? DBNull.Value });
        sql.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text,
            Value = (object?)condition?.Note ?? DBNull.Value });
        sql.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CreateIntake });

        if (await sql.ExecuteScalarAsync(cancellationToken) is not int id)
        {
            throw new ServiceIntakeDeviceNotFoundException();
        }

        await using var audit = WithActor(new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.service_request_acceptance_audit
                (company_id, branch_id, staff_id, request_id, occurred_at)
            VALUES ($1, $2, $3, $4, $5)
            """, connection, transaction), actor);
        audit.Parameters.Add(new NpgsqlParameter { Value = id });
        audit.Parameters.Add(new NpgsqlParameter { Value = request.ReceivedAt });
        if (await audit.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            throw new InvalidOperationException("Kabul denetim kaydı yazılamadı.");
        }

        if (idempotencyKey is not null)
        {
            await using var key = WithActor(new NpgsqlCommand("""
                INSERT INTO repairtwin_e1.service_request_idempotency
                    (company_id, branch_id, staff_id, idempotency_key, payload_hash, request_id)
                VALUES ($1, $2, $3, $4, $5, $6)
                """, connection, transaction), actor);
            key.Parameters.Add(new NpgsqlParameter { Value = idempotencyKey });
            key.Parameters.Add(new NpgsqlParameter { Value = payloadHash! });
            key.Parameters.Add(new NpgsqlParameter { Value = id });
            if (await key.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new InvalidOperationException("Kabul tekrar anahtarı kaydedilemedi.");
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return ServiceRequest.FormatTrackingNumber(id);
    }

    private static async Task<int?> FindReplayAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        DemoIntakeActor actor, string key, byte[] payloadHash, CancellationToken cancellationToken)
    {
        await using var acquire = WithActor(new NpgsqlCommand("""
            SELECT pg_advisory_xact_lock(hashtextextended(
                jsonb_build_array('repairtwin_e1/intake-idempotency'::text, $1::integer, $2::integer, $3::text, $4::text)::text, 0))
            """, connection, transaction), actor);
        acquire.Parameters.Add(new NpgsqlParameter { Value = key });
        await acquire.ExecuteNonQueryAsync(cancellationToken);

        // Read Committed takes a new snapshot after a concurrent holder has committed and released the lock.
        await using var select = WithActor(new NpgsqlCommand("""
            SELECT request_id, payload_hash FROM repairtwin_e1.service_request_idempotency
            WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3 AND idempotency_key = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """, connection, transaction), actor);
        select.Parameters.Add(new NpgsqlParameter { Value = key });
        select.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CreateIntake });
        await using var row = await select.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken))
        {
            return null;
        }

        if (!payloadHash.AsSpan().SequenceEqual(row.GetFieldValue<byte[]>(1)))
        {
            throw new IntakeKeyConflictException();
        }

        return row.GetInt32(0);
    }

    public async Task<string?> FindAcceptanceOutcomeAsync(DemoIntakeActor actor, string reference, CancellationToken cancellationToken)
    {
        await using var query = WithActor(source.CreateCommand("""
            SELECT request_id FROM repairtwin_e1.service_request_idempotency
            WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3 AND idempotency_key = $4
              AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """), actor);
        query.Parameters.Add(new NpgsqlParameter { Value = reference });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.CreateIntake });
        return await query.ExecuteScalarAsync(cancellationToken) is int id ? ServiceRequest.FormatTrackingNumber(id) : null;
    }

    public async Task<DemoIntakeDetails?> FindAsync(DemoIntakeActor actor, string trackingNumber, CancellationToken cancellationToken)
    {
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return null;
        }

        await using var sql = WithActor(source.CreateCommand("""
            SELECT r.device_id, r.fault_description, r.received_at, r.appearance, r.accessories, r.condition_note,
                   r.version, i.started_at, cycle.changed_at, cycle.repair_note, cycle.repaired, delivery.delivered_at,
                   closure.outcome, closure.closed_at, closure.reason
            FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            LEFT JOIN repairtwin_e1.service_request_inspections i USING (company_id, branch_id, request_id)
            LEFT JOIN LATERAL (
                SELECT p.request_version, p.completed_at AS changed_at, p.repair_note, true AS repaired
                FROM repairtwin_e1.service_request_repairs p
                WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                UNION ALL
                SELECT rework.request_version, rework.returned_at, NULL, false
                FROM repairtwin_e1.service_request_reworks rework
                WHERE rework.company_id = r.company_id AND rework.branch_id = r.branch_id AND rework.request_id = r.request_id
            ) cycle ON TRUE
            LEFT JOIN repairtwin_e1.service_request_deliveries delivery
                ON delivery.company_id = r.company_id AND delivery.branch_id = r.branch_id AND delivery.request_id = r.request_id
            LEFT JOIN repairtwin_e1.service_request_closures closure
                ON closure.company_id = r.company_id AND closure.branch_id = r.branch_id AND closure.request_id = r.request_id
            WHERE r.company_id = $1 AND r.branch_id = $2 AND m.staff_id = $3 AND m.active AND r.request_id = $4
            ORDER BY cycle.request_version
            """), actor);
        sql.Parameters.Add(new NpgsqlParameter { Value = id });
        await using var row = await sql.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken))
        {
            return null;
        }

        var deviceId = row.GetInt32(0);
        var fault = row.GetString(1);
        var version = row.GetInt32(6);
        var receivedAt = row.GetFieldValue<DateTimeOffset>(2);
        var deliveredAt = row.IsDBNull(11) ? (DateTimeOffset?)null : row.GetFieldValue<DateTimeOffset>(11);
        DemoIntakeStatus? closure = row.IsDBNull(12) ? null :
            new DemoIntakeStatus((ServiceStatus)row.GetInt32(12), row.GetFieldValue<DateTimeOffset>(13), ClosureReason: row.GetString(14));
        var condition = row.IsDBNull(3) ? null : new IntakeConditionInput((DeviceAppearance)row.GetInt32(3),
            row.IsDBNull(4) ? null : row.GetString(4), row.IsDBNull(5) ? null : row.GetString(5));
        var history = new List<DemoIntakeStatus> { new(ServiceStatus.Received, receivedAt) };
        if (!row.IsDBNull(7))
        {
            history.Add(new DemoIntakeStatus(ServiceStatus.UnderInspection, row.GetFieldValue<DateTimeOffset>(7)));
        }
        do
        {
            if (!row.IsDBNull(8))
            {
                var status = row.GetBoolean(10) ? ServiceStatus.Repaired : ServiceStatus.Rework;
                history.Add(new DemoIntakeStatus(status, row.GetFieldValue<DateTimeOffset>(8), row.IsDBNull(9) ? null : row.GetString(9)));
            }
        }
        while (await row.ReadAsync(cancellationToken));
        if (deliveredAt is { } time)
        {
            history.Add(new DemoIntakeStatus(ServiceStatus.Delivered, time));
        }
        if (closure is not null)
        {
            history.Add(closure);
        }

        return new DemoIntakeDetails(ServiceRequest.FormatTrackingNumber(id), deviceId, fault,
            receivedAt, history[^1].Status, condition, history, version);
    }

    public async Task<InspectionResult> StartInspectionAsync(DemoIntakeActor actor, int id, int version,
        CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // The compare-and-update and history insert succeed or fail as one SQL statement.
        await using var update = WithActor(new NpgsqlCommand("""
            WITH advanced AS (
                UPDATE repairtwin_e1.service_requests
                SET version = version + 1
                WHERE company_id = $1 AND branch_id = $2 AND request_id = $4
                    AND version = $5 AND received_at <= $6
                    AND NOT EXISTS (SELECT 1 FROM repairtwin_e1.service_request_inspections i WHERE i.request_id = $4)
                    AND NOT EXISTS (SELECT 1 FROM repairtwin_e1.service_request_closures c
                        WHERE c.company_id = $1 AND c.branch_id = $2 AND c.request_id = $4)
                    AND repairtwin_e1.has_branch_permission($1, $2, $3, $7)
                RETURNING request_id, company_id, branch_id
            )
            INSERT INTO repairtwin_e1.service_request_inspections (request_id, company_id, branch_id, started_by_staff_id, started_at)
            SELECT request_id, company_id, branch_id, $3, $6 FROM advanced
            RETURNING request_id
            """, connection, transaction), actor);
        update.Parameters.Add(new NpgsqlParameter { Value = id });
        update.Parameters.Add(new NpgsqlParameter { Value = version });
        update.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        update.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.StartInspection });
        if (await update.ExecuteScalarAsync(cancellationToken) is int)
        {
            await transaction.CommitAsync(cancellationToken);
            return InspectionResult.Started;
        }

        // A new statement observes the committed version after a racing update.
        await using var current = WithActor(new NpgsqlCommand("""
            SELECT version FROM repairtwin_e1.service_requests
            WHERE company_id = $1 AND branch_id = $2 AND request_id = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """, connection, transaction), actor);
        current.Parameters.Add(new NpgsqlParameter { Value = id });
        current.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.StartInspection });
        return await current.ExecuteScalarAsync(cancellationToken) switch
        {
            int currentVersion when currentVersion != version => InspectionResult.Stale,
            int => InspectionResult.InvalidTransition,
            _ => InspectionResult.NotFound
        };
    }

    public async Task<AcceptanceAudit?> FindAuditAsync(DemoIntakeActor actor, string trackingNumber, CancellationToken cancellationToken)
    {
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return null;
        }

        await using var sql = WithActor(source.CreateCommand("""
            SELECT a.staff_id, a.occurred_at
            FROM repairtwin_e1.service_request_acceptance_audit a
            WHERE a.company_id = $1 AND a.branch_id = $2 AND a.request_id = $4
                AND repairtwin_e1.has_branch_permission($1, $2, $3, $5)
            """), actor);
        sql.Parameters.Add(new NpgsqlParameter { Value = id });
        sql.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadAcceptanceAudit });
        await using var row = await sql.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new AcceptanceAudit(actor.CompanyId, actor.BranchId, ServiceRequest.FormatTrackingNumber(id),
            row.GetString(0), row.GetFieldValue<DateTimeOffset>(1));
    }

    private static NpgsqlCommand WithActor(NpgsqlCommand sql, DemoIntakeActor actor)
    {
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        return sql;
    }
}

internal sealed record AcceptanceAudit(int CompanyId, int BranchId, string TrackingNumber, string StaffId, DateTimeOffset OccurredAt)
{
    public string EventType => "ServiceRequestReceived";
}

internal sealed class IntakeKeyConflictException() : Exception("Bu Idempotency-Key farklı bir servis kabul isteği için kullanıldı.");

internal enum InspectionResult
{
    Started,
    Stale,
    InvalidTransition,
    NotFound
}
