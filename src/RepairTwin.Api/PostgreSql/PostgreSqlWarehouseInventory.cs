using Npgsql;
using RepairTwin.Application;

namespace RepairTwin.Api.PostgreSql;

internal sealed record WarehouseStockRead(bool Allowed, CentralWarehouseStockPage? Page = null);

internal sealed class PostgreSqlWarehouseInventory(NpgsqlDataSource source)
{
    public async Task<IReadOnlyList<CentralWarehouse>?> ListAsync(DemoIntakeActor actor, CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed)
            SELECT permission.allowed, w.warehouse_id, w.code, w.name
            FROM permission
            LEFT JOIN repairtwin_e1.warehouses w ON permission.allowed AND w.company_id = $1 AND w.branch_id = $2
            ORDER BY w.warehouse_id
            """), actor);
        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        var warehouses = new List<CentralWarehouse>();
        while (await row.ReadAsync(cancellationToken))
        {
            if (!row.GetBoolean(0))
            {
                return null;
            }
            if (!row.IsDBNull(1))
            {
                warehouses.Add(ReadWarehouse(row));
            }
        }

        return warehouses;
    }

    public async Task<WarehouseStockRead> ReadStockAsync(DemoIntakeActor actor, int warehouseId, int afterPartId, int limit,
        CancellationToken cancellationToken)
    {
        await using var query = WithScope(source.CreateCommand("""
            WITH permission AS (SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed)
            SELECT permission.allowed, w.warehouse_id, w.code, w.name,
                page.part_id, p.sku, p.name, page.on_hand, page.reserved, page.reorder_point
            FROM permission
            LEFT JOIN repairtwin_e1.warehouses w ON permission.allowed AND w.company_id = $1 AND w.branch_id = $2
                AND w.warehouse_id = $5
            LEFT JOIN LATERAL (
                SELECT s.part_id, s.on_hand, s.reserved, s.reorder_point FROM repairtwin_e1.warehouse_stock s
                WHERE s.company_id = w.company_id AND s.branch_id = w.branch_id AND s.warehouse_id = w.warehouse_id
                    AND s.part_id > $6
                ORDER BY s.part_id
                LIMIT $7
            ) page ON TRUE
            LEFT JOIN repairtwin_e1.inventory_parts p ON p.company_id = w.company_id AND p.part_id = page.part_id
            ORDER BY page.part_id
            """), actor);
        query.Parameters.Add(new NpgsqlParameter { Value = warehouseId });
        query.Parameters.Add(new NpgsqlParameter { Value = afterPartId });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });

        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new WarehouseStockRead(false);
        }
        if (row.IsDBNull(1))
        {
            return new WarehouseStockRead(true);
        }

        var warehouse = ReadWarehouse(row);
        var items = new List<CentralStockItem>(limit);
        do
        {
            if (row.IsDBNull(4))
            {
                break;
            }
            if (items.Count == limit)
            {
                return new WarehouseStockRead(true, new CentralWarehouseStockPage(warehouse, items, items[^1].PartId));
            }

            items.Add(new CentralStockItem(row.GetInt32(4), row.GetString(5), row.GetString(6), row.GetInt32(7), row.GetInt32(8),
                row.IsDBNull(9) ? null : row.GetInt32(9)));
        }
        while (await row.ReadAsync(cancellationToken));

        return new WarehouseStockRead(true, new CentralWarehouseStockPage(warehouse, items, null));
    }

    private static CentralWarehouse ReadWarehouse(NpgsqlDataReader row) => new(row.GetInt32(1), row.GetString(2), row.GetString(3));

    private static NpgsqlCommand WithScope(NpgsqlCommand query, DemoIntakeActor actor)
    {
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadInventory });
        return query;
    }
}
