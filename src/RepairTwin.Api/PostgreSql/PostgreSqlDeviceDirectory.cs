using Npgsql;
using NpgsqlTypes;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal sealed record DeviceHistoryRead(bool Allowed, CentralDeviceServiceHistory? History = null);

internal sealed class PostgreSqlDeviceDirectory(NpgsqlDataSource source)
{
    public async Task<CentralDevicePage?> ListAsync(DemoIntakeActor actor, int afterDeviceId, int limit, CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed)
            SELECT permission.allowed, page.device_id, page.model, page.serial_number, page.customer_id, c.name
            FROM permission
            LEFT JOIN LATERAL (
                SELECT d.device_id, d.model, d.serial_number, d.customer_id
                FROM repairtwin_e1.devices d
                WHERE permission.allowed AND d.company_id = $1 AND d.branch_id = $2 AND d.device_id > $5
                ORDER BY d.device_id
                LIMIT $6
            ) page ON TRUE
            LEFT JOIN repairtwin_e1.customers c ON c.company_id = $1 AND c.customer_id = page.customer_id
            ORDER BY page.device_id
            """), actor);
        query.Parameters.Add(new NpgsqlParameter { Value = afterDeviceId });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });

        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        var devices = new List<CentralDeviceProfile>(limit);
        while (await row.ReadAsync(cancellationToken))
        {
            if (!row.GetBoolean(0))
            {
                return null;
            }
            if (row.IsDBNull(1))
            {
                break;
            }
            if (devices.Count == limit)
            {
                return new CentralDevicePage(devices, devices[^1].DeviceId);
            }

            devices.Add(ReadProfile(row));
        }

        return new CentralDevicePage(devices, null);
    }

    public async Task<DeviceHistoryRead> ReadHistoryAsync(DemoIntakeActor actor, int deviceId, IntakeQueueCursor? before, int limit,
        CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed)
            SELECT permission.allowed, d.device_id, d.model, d.serial_number, d.customer_id, c.name,
                page.request_id, page.received_at, page.status
            FROM permission
            LEFT JOIN repairtwin_e1.devices d
                ON permission.allowed AND d.company_id = $1 AND d.branch_id = $2 AND d.device_id = $5
            LEFT JOIN repairtwin_e1.customers c ON c.company_id = d.company_id AND c.customer_id = d.customer_id
            LEFT JOIN LATERAL (
                SELECT stage.request_id, stage.received_at, stage.status
                FROM repairtwin_e1.current_service_request_stage stage
                WHERE stage.company_id = d.company_id AND stage.branch_id = d.branch_id AND stage.device_id = d.device_id
                    AND ($6 IS NULL OR (stage.received_at, stage.request_id) < ($6, $7))
                ORDER BY stage.received_at DESC, stage.request_id DESC
                LIMIT $8
            ) page ON TRUE
            ORDER BY page.received_at DESC NULLS LAST, page.request_id DESC
            """), actor);
        query.Parameters.Add(new NpgsqlParameter { Value = deviceId });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz,
            Value = (object?)before?.ReceivedAt.ToUniversalTime() ?? DBNull.Value });
        query.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)before?.RequestId ?? DBNull.Value });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });

        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new DeviceHistoryRead(false);
        }
        if (row.IsDBNull(1))
        {
            return new DeviceHistoryRead(true);
        }

        var profile = ReadProfile(row);
        var visits = new List<CentralDeviceVisit>(limit);
        var lastRequestId = 0;
        do
        {
            if (row.IsDBNull(6))
            {
                break;
            }
            if (visits.Count == limit)
            {
                var cursor = new IntakeQueueCursor(visits[^1].ReceivedAt, lastRequestId);
                return new DeviceHistoryRead(true, new CentralDeviceServiceHistory(profile, visits, cursor));
            }

            lastRequestId = row.GetInt32(6);
            visits.Add(new CentralDeviceVisit(ServiceRequest.FormatTrackingNumber(lastRequestId), row.GetFieldValue<DateTimeOffset>(7),
                (ServiceStatus)row.GetInt32(8)));
        }
        while (await row.ReadAsync(cancellationToken));

        return new DeviceHistoryRead(true, new CentralDeviceServiceHistory(profile, visits, null));
    }

    private static CentralDeviceProfile ReadProfile(NpgsqlDataReader row) => new(row.GetInt32(1), row.GetString(2),
        row.IsDBNull(3) ? null : row.GetString(3), row.IsDBNull(4) ? null : row.GetInt32(4), row.IsDBNull(5) ? null : row.GetString(5));

    private static NpgsqlCommand WithScope(NpgsqlCommand query, DemoIntakeActor actor)
    {
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadCustomers });
        return query;
    }
}
