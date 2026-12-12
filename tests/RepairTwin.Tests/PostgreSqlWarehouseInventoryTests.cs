using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.Application;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlWarehouseInventoryTests
{
    private const string BranchOne = "/api/companies/1/branches/1/warehouses";
    private const string BranchTwo = "/api/companies/1/branches/2/warehouses";

    [PostgreSqlFact]
    public async Task StockUsesCurrentPermissionAndKeepsEachWarehouseAndBranchSeparate()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (application, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = application;
        await app.StartAsync();
        var endpoint = new Uri(Assert.Single(app.Urls));
        using var branchOne = Client(endpoint, logins, "e1-staff-1-1");
        using var branchTwo = Client(endpoint, logins, "e1-staff-1-2");
        using var auditor = Client(endpoint, logins, "e1-auditor-1-1");
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.warehouses VALUES (1, 1, 2, 'SPARE', 'Sentetik boş depo');
            UPDATE repairtwin_e1.warehouse_stock SET reserved = 6
            WHERE company_id = 1 AND branch_id = 1 AND warehouse_id = 1 AND part_id = 1;
            """);

        var warehouses = await branchOne.GetFromJsonAsync<CentralWarehouse[]>(BranchOne);
        Assert.NotNull(warehouses);
        Assert.Equal(new[] { "MAIN", "SPARE" }, warehouses.Select(warehouse => warehouse.Code));
        var stockPath = $"{BranchOne}/1/stock";
        using var response = await branchOne.GetAsync($"{stockPath}?limit=1");
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var firstPage = await response.Content.ReadFromJsonAsync<CentralWarehouseStockPage>();
        Assert.NotNull(firstPage);
        Assert.Equal(warehouses[0], firstPage.Warehouse);
        var fan = Assert.Single(firstPage.Items);
        Assert.Equal((1, "DEMO-FAN", 8, 6, 2), (fan.PartId, fan.Sku, fan.OnHand, fan.Reserved, fan.Available));
        Assert.True(fan.RequiresReorder);
        Assert.Equal(1, firstPage.AfterPartId);
        var next = await branchOne.GetFromJsonAsync<CentralWarehouseStockPage>($"{stockPath}?afterPartId={firstPage.AfterPartId}");
        Assert.NotNull(next);
        Assert.Null(next.AfterPartId);
        Assert.Equal("DEMO-CABLE", Assert.Single(next.Items).Sku);
        Assert.True(next.Items[0].RequiresReorder);
        var empty = await branchOne.GetFromJsonAsync<CentralWarehouseStockPage>($"{BranchOne}/2/stock");
        Assert.NotNull(empty);
        Assert.Equal("SPARE", empty.Warehouse.Code);
        Assert.Empty(empty.Items);
        var second = await branchTwo.GetFromJsonAsync<CentralWarehouseStockPage>($"{BranchTwo}/1/stock");
        Assert.NotNull(second);
        Assert.Collection(second.Items,
            item => Assert.Equal(("DEMO-FAN", 3, 0, true), (item.Sku, item.Available, item.Reserved, item.RequiresReorder)),
            item => Assert.Equal(("DEMO-SEAL", 6, false), (item.Sku, item.Available, item.RequiresReorder)));
        await AssertStatusAsync(branchTwo, $"{BranchTwo}/2/stock", HttpStatusCode.NotFound);
        await AssertStatusAsync(branchTwo, stockPath, HttpStatusCode.Forbidden);
        await AssertStatusAsync(auditor, stockPath, HttpStatusCode.Forbidden);
        await AssertStatusAsync(branchOne, stockPath.Replace("/companies/1/", "/companies/2/"), HttpStatusCode.Forbidden);
        await AssertStatusAsync(branchOne, $"{stockPath}?afterPartId=0", HttpStatusCode.BadRequest);
        await AssertStatusAsync(branchOne, $"{stockPath}?limit=101", HttpStatusCode.BadRequest);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            DELETE FROM repairtwin_e1.branch_role_permissions WHERE role_code = 'intake_operator' AND permission_code = 'inventory.read';
            """);
        await AssertStatusAsync(branchOne, BranchOne, HttpStatusCode.Forbidden);
        await AssertStatusAsync(branchOne, stockPath, HttpStatusCode.Forbidden);
    }

    [PostgreSqlFact]
    public async Task AdditiveMigrationPreservesIntakeAndDoesNotReseedBalancesOnRestart()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        await database.InstallThroughAsync(15);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.service_requests
                (company_id, branch_id, device_id, received_by_staff_id, fault_description, received_at)
            VALUES (1, 1, 1, 'e1-staff-1-1', 'Mevcut sentetik kabul', now());
            """);
        var (upgraded, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await upgraded.DisposeAsync();
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.warehouse_stock SET on_hand = 9
            WHERE company_id = 1 AND branch_id = 1 AND warehouse_id = 1 AND part_id = 1;
            """);
        var badRange = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            UPDATE repairtwin_e1.warehouse_stock SET reserved = 10
            WHERE company_id = 1 AND branch_id = 1 AND warehouse_id = 1 AND part_id = 1;
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, badRange.SqlState);
        var badWarehouse = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.warehouse_stock (company_id, branch_id, warehouse_id, part_id, on_hand) VALUES (1, 2, 99, 1, 1);
            """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, badWarehouse.SqlState);
        var badPart = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            INSERT INTO repairtwin_e1.warehouse_stock (company_id, branch_id, warehouse_id, part_id, on_hand) VALUES (1, 2, 1, 99, 1);
            """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, badPart.SqlState);

        var (restarted, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = restarted;
        await app.StartAsync();
        using var branch = Client(new Uri(Assert.Single(app.Urls)), logins, "e1-staff-1-1");
        var result = await branch.GetFromJsonAsync<CentralWarehouseStockPage>($"{BranchOne}/1/stock");
        Assert.Equal(9, Assert.Single(result!.Items, item => item.Sku == "DEMO-FAN").OnHand);
        using var existing = await branch.GetAsync("/api/companies/1/branches/1/service-requests/RT-000001");
        existing.EnsureSuccessStatusCode();
        Assert.Contains("Mevcut sentetik kabul", await existing.Content.ReadAsStringAsync());
    }

    private static async Task AssertStatusAsync(HttpClient client, string route, HttpStatusCode expected)
    {
        using var result = await client.GetAsync(route);
        Assert.Equal(expected, result.StatusCode);
    }

    private static HttpClient Client(Uri address, IReadOnlyList<DemoBranchLogin> logins, string staffId) => new()
    {
        BaseAddress = address,
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", Assert.Single(logins, login => login.StaffId == staffId).Token) }
    };
}
