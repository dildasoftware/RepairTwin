using Npgsql;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlWarehouseScopeTests
{
    [PostgreSqlFact]
    public async Task MigrationSeedsOneMainWarehouseInEachDemoBranch()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (application, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = application;
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT company_id, branch_id, warehouse_id, code
            FROM repairtwin_e1.warehouses
            ORDER BY company_id, branch_id, warehouse_id
            """);
        await using var reader = await command.ExecuteReaderAsync();
        var warehouses = new List<(int CompanyId, int BranchId, int WarehouseId, string Code)>();
        while (await reader.ReadAsync())
        {
            warehouses.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3)));
        }

        Assert.Collection(warehouses,
            first => Assert.Equal((1, 1, 1, "MAIN"), first),
            second => Assert.Equal((1, 2, 1, "MAIN"), second));
    }

    [PostgreSqlFact]
    public async Task WarehouseIdentityAndCodeAreUniqueOnlyWithinTheOwningBranch()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (application, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = application;
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.companies (company_id, name) VALUES (99, 'E1 unrelated company');
            INSERT INTO repairtwin_e1.branches (company_id, branch_id, name) VALUES (99, 1, 'E1 unrelated branch');
            INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
            VALUES (1, 1, 2, 'SPARE', 'First branch spare depot'),
                   (1, 2, 2, 'SPARE', 'Second branch spare depot'),
                   (99, 1, 2, 'SPARE', 'Unrelated company spare depot');
            """);

        var wrongCompanyBranch = await Assert.ThrowsAsync<PostgresException>(() =>
            PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
                VALUES (99, 2, 3, 'MISMATCH', 'Warehouse with an invalid branch');
                """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongCompanyBranch.SqlState);
        Assert.Equal("warehouse_branch_scope", wrongCompanyBranch.ConstraintName);

        var duplicateCode = await Assert.ThrowsAsync<PostgresException>(() =>
            PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
                VALUES (1, 1, 3, 'SPARE', 'Repeated warehouse code');
                """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateCode.SqlState);
        Assert.Equal("warehouse_branch_code", duplicateCode.ConstraintName);

        var duplicateId = await Assert.ThrowsAsync<PostgresException>(() =>
            PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
                VALUES (1, 1, 2, 'ANOTHER', 'Repeated warehouse ID');
                """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateId.SqlState);
        Assert.Equal("warehouses_pkey", duplicateId.ConstraintName);
    }

    [PostgreSqlFact]
    public async Task DatabaseRejectsNonPositiveWarehouseIdsAndBlankDetails()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (application, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = application;

        var invalidId = await Assert.ThrowsAsync<PostgresException>(() =>
            PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
                VALUES (1, 1, 0, 'INVALID', 'Warehouse with an invalid ID');
                """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalidId.SqlState);
        Assert.Equal("warehouse_positive_id", invalidId.ConstraintName);

        var blankCode = await Assert.ThrowsAsync<PostgresException>(() =>
            PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
                VALUES (1, 1, 2, E' \t', 'Warehouse without a code');
                """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blankCode.SqlState);
        Assert.Equal("warehouse_code_not_blank", blankCode.ConstraintName);

        var blankName = await Assert.ThrowsAsync<PostgresException>(() =>
            PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
                VALUES (1, 1, 2, 'UNNAMED', E'\n ');
                """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blankName.SqlState);
        Assert.Equal("warehouse_name_not_blank", blankName.ConstraintName);
    }

    [PostgreSqlFact]
    public async Task WarehouseMigrationKeepsExistingIntakeWhenAnOptionalDemoBranchWasRemoved()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (existing, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using (existing)
        {
            // Recreate the version 5 state in this disposable test database.
            await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
                DROP TABLE repairtwin_e1.warehouses;
                DELETE FROM repairtwin_e1.schema_versions WHERE version = 6;
                DELETE FROM repairtwin_e1.staff_membership_roles WHERE company_id = 1 AND branch_id = 2;
                DELETE FROM repairtwin_e1.staff_memberships WHERE company_id = 1 AND branch_id = 2;
                DELETE FROM repairtwin_e1.devices WHERE company_id = 1 AND branch_id = 2;
                DELETE FROM repairtwin_e1.branches WHERE company_id = 1 AND branch_id = 2;
                INSERT INTO repairtwin_e1.service_requests
                    (company_id, branch_id, device_id, received_by_staff_id, fault_description, received_at)
                VALUES (1, 1, 1, 'e1-staff-1-1', 'Existing intake', now());
                """);
        }

        var (upgraded, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = upgraded;
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT (SELECT count(*) FROM repairtwin_e1.warehouses),
                   (SELECT fault_description FROM repairtwin_e1.service_requests WHERE request_id = 1)
            """);
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        Assert.Equal(1L, row.GetInt64(0));
        Assert.Equal("Existing intake", row.GetString(1));
    }
}
