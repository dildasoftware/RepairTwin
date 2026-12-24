using Npgsql;

namespace RepairTwin.Api.PostgreSql;

internal static class PostgreSqlDemo
{
    public static NpgsqlDataSource CreateDataSource(string connectionString)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        if (settings.Host is not ("127.0.0.1" or "::1" or "localhost") ||
            settings.Database is not { } database || !database.StartsWith("repairtwin_e1_", StringComparison.Ordinal))
        {
            throw new ArgumentException("E1 için yerel ve repairtwin_e1_ önekli sentetik PostgreSQL veritabanı seçin.");
        }

        return NpgsqlDataSource.Create(settings.ConnectionString);
    }

    public static async Task InitializeAsync(NpgsqlDataSource source, DemoBranchDirectory directory)
    {
        await using var connection = await source.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var bootstrap = new NpgsqlCommand("""
            SELECT pg_advisory_xact_lock(hashtext('repairtwin_e1/schema'));
            CREATE SCHEMA IF NOT EXISTS repairtwin_e1;
            CREATE TABLE IF NOT EXISTS repairtwin_e1.schema_versions (version integer PRIMARY KEY);
            """, connection, transaction);
        await bootstrap.ExecuteNonQueryAsync();

        await ApplyMigrationAsync(connection, transaction, 1, "001_branch_intake.sql");
        await ApplyMigrationAsync(connection, transaction, 2, "002_acceptance_audit.sql");
        await ApplyMigrationAsync(connection, transaction, 3, "003_branch_roles.sql");
        await ApplyMigrationAsync(connection, transaction, 4, "004_intake_idempotency.sql");
        await ApplyMigrationAsync(connection, transaction, 5, "005_inspection_version.sql");
        await ApplyMigrationAsync(connection, transaction, 6, "006_branch_warehouses.sql");
        await ApplyMigrationAsync(connection, transaction, 7, "007_branch_intake_queue.sql");
        await ApplyMigrationAsync(connection, transaction, 8, "008_workshop_technicians.sql");
        await ApplyMigrationAsync(connection, transaction, 9, "009_work_order_assignment.sql");
        await ApplyMigrationAsync(connection, transaction, 10, "010_work_order_history_access.sql");
        await ApplyMigrationAsync(connection, transaction, 11, "011_assigned_work_queue.sql");
        await ApplyMigrationAsync(connection, transaction, 12, "012_service_repair_completion.sql");
        await ApplyMigrationAsync(connection, transaction, 13, "013_service_quality_check.sql");
        await ApplyMigrationAsync(connection, transaction, 14, "014_quality_gated_delivery.sql");
        await ApplyMigrationAsync(connection, transaction, 15, "015_quality_gated_rework.sql");
        await ApplyMigrationAsync(connection, transaction, 16, "016_warehouse_inventory.sql");
        await ApplyMigrationAsync(connection, transaction, 17, "017_work_order_part_movements.sql");
        await ApplyMigrationAsync(connection, transaction, 18, "018_service_closures.sql");
        await ApplyMigrationAsync(connection, transaction, 19, "019_work_order_quotes.sql");
        await ApplyMigrationAsync(connection, transaction, 20, "020_branch_operations_summary.sql");
        await ApplyMigrationAsync(connection, transaction, 21, "021_central_customer_devices.sql");
        await ApplyMigrationAsync(connection, transaction, 22, "022_staff_credentials.sql");
        await ApplyMigrationAsync(connection, transaction, 23, "023_staff_auth_events.sql");
        await ApplyMigrationAsync(connection, transaction, 24, "024_customer_tracking_links.sql");
        await ApplyMigrationAsync(connection, transaction, 25, "025_staff_administration.sql");
        await ApplyMigrationAsync(connection, transaction, 26, "026_online_quote_approval.sql");

        await transaction.CommitAsync();

        await using var members = new NpgsqlCommand("""
            SELECT m.company_id, m.branch_id, min(d.device_id), m.staff_id
            FROM repairtwin_e1.staff_memberships m
            JOIN repairtwin_e1.devices d USING (company_id, branch_id)
            GROUP BY m.company_id, m.branch_id, m.staff_id
            ORDER BY m.company_id, m.branch_id, m.staff_id
            """, connection);
        await using var rows = await members.ExecuteReaderAsync();
        var logins = new List<DemoBranchLogin>();
        while (await rows.ReadAsync())
        {
            logins.Add(DemoBranchDirectory.CreateLogin(rows.GetInt32(0), rows.GetInt32(1), rows.GetInt32(2), rows.GetString(3)));
        }

        directory.LoadLogins(logins);
    }

    private static async Task ApplyMigrationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int version, string file)
    {
        await using var installed = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM repairtwin_e1.schema_versions WHERE version = $1)", connection, transaction);
        installed.Parameters.Add(new NpgsqlParameter { Value = version });
        if (await installed.ExecuteScalarAsync() is true)
        {
            return;
        }

        await using var script = typeof(PostgreSqlDemo).Assembly.GetManifestResourceStream($"RepairTwin.Api.PostgreSql.{file}")
            ?? throw new InvalidOperationException($"E1 PostgreSQL şema dosyası bulunamadı: {file}");
        using var contents = new StreamReader(script);
        await using var migrate = new NpgsqlCommand(await contents.ReadToEndAsync(), connection, transaction);
        await migrate.ExecuteNonQueryAsync();
        await using var record = new NpgsqlCommand("INSERT INTO repairtwin_e1.schema_versions VALUES ($1)", connection, transaction);
        record.Parameters.Add(new NpgsqlParameter { Value = version });
        await record.ExecuteNonQueryAsync();
    }
}
