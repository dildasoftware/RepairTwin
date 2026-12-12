using Npgsql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

internal sealed record WorkOrderStockRead(bool Allowed, CentralWorkOrderStockPage? Page = null);

internal sealed class PostgreSqlWorkOrderStock(NpgsqlDataSource source)
{
    public async Task<WorkOrderStockRead> ReadAsync(DemoIntakeActor actor, int requestId, int warehouseId, int afterPartId, int limit,
        CancellationToken cancellationToken)
    {
        await using var query = source.CreateCommand("""
            WITH permission AS (
                SELECT repairtwin_e1.has_branch_permission($1, $2, $3, $4) AS allowed,
                    repairtwin_e1.has_branch_permission($1, $2, $3, $5) AS can_allocate
            )
            SELECT permission.allowed, r.version,
                permission.can_allocate AND closed.request_id IS NULL AND (b.request_id IS NOT NULL OR (i.request_id IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM repairtwin_e1.service_request_repairs p
                    WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
                ))),
                w.warehouse_id, w.code, w.name, page.part_id, p.sku, p.name, page.on_hand, page.reserved, page.reorder_point,
                COALESCE(a.reserved, 0), COALESCE(a.used, 0),
                repairtwin_e1.has_unapproved_latest_quote(r.company_id, r.branch_id, r.request_id)
            FROM permission
            LEFT JOIN repairtwin_e1.service_requests r
                ON permission.allowed AND r.company_id = $1 AND r.branch_id = $2 AND r.request_id = $6
            LEFT JOIN repairtwin_e1.work_order_assignments plan
                ON plan.company_id = r.company_id AND plan.branch_id = r.branch_id AND plan.request_id = r.request_id
            LEFT JOIN repairtwin_e1.service_request_closures closed
                ON closed.company_id = r.company_id AND closed.branch_id = r.branch_id AND closed.request_id = r.request_id
            LEFT JOIN repairtwin_e1.service_request_inspections i
                ON i.company_id = plan.company_id AND i.branch_id = plan.branch_id AND i.request_id = plan.request_id
            LEFT JOIN repairtwin_e1.service_request_reworks b
                ON b.company_id = plan.company_id AND b.branch_id = plan.branch_id AND b.request_id = plan.request_id
                AND b.request_version = r.version
            LEFT JOIN repairtwin_e1.warehouses w
                ON w.company_id = plan.company_id AND w.branch_id = plan.branch_id AND w.warehouse_id = $7
            LEFT JOIN LATERAL (
                SELECT s.part_id, s.on_hand, s.reserved, s.reorder_point
                FROM repairtwin_e1.warehouse_stock s
                WHERE s.company_id = w.company_id AND s.branch_id = w.branch_id AND s.warehouse_id = w.warehouse_id
                    AND s.part_id > $8
                ORDER BY s.part_id
                LIMIT $9
            ) page ON TRUE
            LEFT JOIN repairtwin_e1.inventory_parts p ON p.company_id = w.company_id AND p.part_id = page.part_id
            LEFT JOIN repairtwin_e1.work_order_part_allocations a
                ON a.company_id = plan.company_id AND a.branch_id = plan.branch_id AND a.request_id = plan.request_id
                AND a.warehouse_id = w.warehouse_id AND a.part_id = page.part_id
            ORDER BY page.part_id
            """);
        query.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        query.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.ReadInventory });
        query.Parameters.Add(new NpgsqlParameter { Value = DemoBranchAccess.AllocateInventory });
        query.Parameters.Add(new NpgsqlParameter { Value = requestId });
        query.Parameters.Add(new NpgsqlParameter { Value = warehouseId });
        query.Parameters.Add(new NpgsqlParameter { Value = afterPartId });
        query.Parameters.Add(new NpgsqlParameter { Value = limit + 1 });

        await using var row = await query.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || !row.GetBoolean(0))
        {
            return new WorkOrderStockRead(false);
        }
        if (row.IsDBNull(3))
        {
            return new WorkOrderStockRead(true);
        }

        var version = row.GetInt32(1);
        var canMove = row.GetBoolean(2);
        var quoteApprovalRequired = row.GetBoolean(14);
        var warehouse = new CentralWarehouse(row.GetInt32(3), row.GetString(4), row.GetString(5));
        var items = new List<CentralWorkOrderStockItem>(limit);
        int? nextPartId = null;
        do
        {
            if (row.IsDBNull(6))
            {
                break;
            }
            if (items.Count == limit)
            {
                nextPartId = items[^1].Stock.PartId;
                break;
            }

            var stock = new CentralStockItem(row.GetInt32(6), row.GetString(7), row.GetString(8), row.GetInt32(9), row.GetInt32(10),
                row.IsDBNull(11) ? null : row.GetInt32(11));
            items.Add(new CentralWorkOrderStockItem(stock, row.GetInt32(12), row.GetInt32(13)));
        }
        while (await row.ReadAsync(cancellationToken));

        return new WorkOrderStockRead(true, new CentralWorkOrderStockPage(ServiceRequest.FormatTrackingNumber(requestId), version,
            canMove, warehouse, items, nextPartId, quoteApprovalRequired));
    }
}
