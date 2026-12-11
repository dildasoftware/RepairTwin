using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Tests;

internal readonly record struct TargetIntakeDevice(int CompanyId, int BranchId, int DeviceId);

internal sealed record TransferredIntake(int RequestId, TargetIntakeDevice Device, string StaffId, DateTimeOffset ReceivedAt,
    string FaultDescription, DeviceAppearance? Appearance, string? Accessories, string? ConditionNote);

internal sealed record IntakeReconciliation(int SourceCount, int TimestampAdjustments, IReadOnlyList<TransferredIntake> TargetRows);

// This rehearsal is called by integration tests with a generated SQLite file and an isolated PostgreSQL database.
internal static class IntakeTransferRehearsal
{
    public const string ImportStaff = "e1-rehearsal-import";

    public static async Task<IntakeReconciliation> RunAsync(string sqlitePath, string targetConnection,
        IReadOnlyDictionary<int, TargetIntakeDevice> devices, bool commit)
    {
        var source = await ReadSourceAsync(sqlitePath);
        var expected = new List<TransferredIntake>(source.Count);
        var timestampAdjustments = 0;
        foreach (var request in source)
        {
            if (!devices.TryGetValue(request.DeviceId, out var device))
            {
                throw new InvalidOperationException($"No target device mapping for SQLite device {request.DeviceId}.");
            }

            var ticksBelowMicrosecond = request.ReceivedAt.UtcTicks % 10;
            if (ticksBelowMicrosecond != 0)
            {
                timestampAdjustments++;
            }
            var condition = request.IntakeCondition;
            expected.Add(new TransferredIntake(request.Id, device, ImportStaff, request.ReceivedAt.AddTicks(-ticksBelowMicrosecond),
                request.FaultDescription, condition?.Appearance, condition?.Accessories, condition?.Note));
        }

        var nextId = checked(expected.Last().RequestId + 1);
        await using var target = NpgsqlDataSource.Create(targetConnection);
        await using var connection = await target.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var lockRequests = new NpgsqlCommand(
            "LOCK TABLE repairtwin_e1.service_requests IN SHARE ROW EXCLUSIVE MODE", connection, transaction);
        await lockRequests.ExecuteNonQueryAsync();
        await using var occupied = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM repairtwin_e1.service_requests)", connection, transaction);
        if (await occupied.ExecuteScalarAsync() is true)
        {
            throw new InvalidOperationException("The rehearsal target must have no existing service requests.");
        }

        await using var staff = new NpgsqlCommand("INSERT INTO repairtwin_e1.staff (staff_id) VALUES ($1)", connection, transaction);
        staff.Parameters.Add(new NpgsqlParameter { Value = ImportStaff });
        await staff.ExecuteNonQueryAsync();

        foreach (var scope in expected.Select(row => (row.Device.CompanyId, row.Device.BranchId)).Distinct())
        {
            await using var membership = new NpgsqlCommand("""
                INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id, active) VALUES ($1, $2, $3, false)
                """, connection, transaction);
            membership.Parameters.Add(new NpgsqlParameter { Value = scope.CompanyId });
            membership.Parameters.Add(new NpgsqlParameter { Value = scope.BranchId });
            membership.Parameters.Add(new NpgsqlParameter { Value = ImportStaff });
            await membership.ExecuteNonQueryAsync();
        }

        foreach (var row in expected)
        {
            await InsertAsync(connection, transaction, row);
        }

        await using var restartIdentity = new NpgsqlCommand(FormattableString.Invariant(
            $"ALTER TABLE repairtwin_e1.service_requests ALTER COLUMN request_id RESTART WITH {nextId}"), connection, transaction);
        await restartIdentity.ExecuteNonQueryAsync();
        var actual = await ReadTargetAsync(connection, transaction);
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException($"Intake reconciliation failed (source {expected.Count}, target {actual.Count}).");
        }

        if (commit)
        {
            await transaction.CommitAsync();
        }
        else
        {
            await transaction.RollbackAsync();
        }

        return new IntakeReconciliation(source.Count, timestampAdjustments, actual);
    }

    private static async Task<List<ServiceRequest>> ReadSourceAsync(string sqlitePath)
    {
        var options = new SqliteConnectionStringBuilder { DataSource = sqlitePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        await using var connection = new SqliteConnection(options.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = connection.BeginTransaction(deferred: true);
        var dbOptions = new DbContextOptionsBuilder<RepairTwinDbContext>().UseSqlite(connection).Options;
        await using var db = new RepairTwinDbContext(dbOptions);
        await db.Database.UseTransactionAsync(transaction);
        var rows = await db.ServiceRequests.AsNoTracking().Include(request => request.IntakeCondition)
            .Include(request => request.History).OrderBy(request => request.Id).ToListAsync();
        if (rows.Count == 0 || await db.WorkOrders.AnyAsync() || rows.Any(request =>
            request.Status != ServiceStatus.Received || request.RepairNote is not null || request.History.Count != 1 ||
            request.History[0].Status != ServiceStatus.Received || request.History[0].ChangedAt != request.ReceivedAt))
        {
            throw new InvalidOperationException("The rehearsal requires first acceptances without later service history or work orders.");
        }

        return rows;
    }

    private static async Task InsertAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TransferredIntake row)
    {
        await using var insert = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.service_requests (request_id, company_id, branch_id, device_id, received_by_staff_id,
                received_at, fault_description, appearance, accessories, condition_note)
            OVERRIDING SYSTEM VALUE VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)
            """, connection, transaction);
        insert.Parameters.Add(new NpgsqlParameter { Value = row.RequestId });
        insert.Parameters.Add(new NpgsqlParameter { Value = row.Device.CompanyId });
        insert.Parameters.Add(new NpgsqlParameter { Value = row.Device.BranchId });
        insert.Parameters.Add(new NpgsqlParameter { Value = row.Device.DeviceId });
        insert.Parameters.Add(new NpgsqlParameter { Value = row.StaffId });
        insert.Parameters.Add(new NpgsqlParameter { Value = row.ReceivedAt });
        insert.Parameters.Add(new NpgsqlParameter { Value = row.FaultDescription });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer,
            Value = row.Appearance is { } appearance ? (int)appearance : DBNull.Value });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)row.Accessories ?? DBNull.Value });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)row.ConditionNote ?? DBNull.Value });
        await insert.ExecuteNonQueryAsync();
    }

    private static async Task<List<TransferredIntake>> ReadTargetAsync(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        await using var command = new NpgsqlCommand("""
            SELECT request_id, company_id, branch_id, device_id, received_by_staff_id,
                   received_at, fault_description, appearance, accessories, condition_note
            FROM repairtwin_e1.service_requests ORDER BY request_id
            """, connection, transaction);
        await using var rows = await command.ExecuteReaderAsync();
        var result = new List<TransferredIntake>();
        while (await rows.ReadAsync())
        {
            result.Add(new TransferredIntake(rows.GetInt32(0), new TargetIntakeDevice(rows.GetInt32(1), rows.GetInt32(2), rows.GetInt32(3)),
                rows.GetString(4), rows.GetFieldValue<DateTimeOffset>(5), rows.GetString(6),
                rows.IsDBNull(7) ? null : (DeviceAppearance)rows.GetInt32(7),
                rows.IsDBNull(8) ? null : rows.GetString(8), rows.IsDBNull(9) ? null : rows.GetString(9)));
        }

        return result;
    }
}
