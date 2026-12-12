namespace RepairTwin.Application;

public sealed record CentralWarehouse(int Id, string Code, string Name);

public sealed record CentralStockItem(int PartId, string Sku, string Name, int OnHand, int Reserved, int? ReorderPoint)
{
    public int Available => OnHand - Reserved;
    public bool RequiresReorder => ReorderPoint is int threshold && Available <= threshold;
}

public sealed record CentralWarehouseStockPage(CentralWarehouse Warehouse, IReadOnlyList<CentralStockItem> Items, int? AfterPartId);
