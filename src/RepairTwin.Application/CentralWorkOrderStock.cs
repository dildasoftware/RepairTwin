namespace RepairTwin.Application;

public sealed record CentralWorkOrderStockItem(CentralStockItem Stock, int ReservedForOrder, int UsedForOrder);

public sealed record CentralWorkOrderStockPage(string TrackingNumber, int RequestVersion, bool CanMove,
    CentralWarehouse Warehouse, IReadOnlyList<CentralWorkOrderStockItem> Items, int? AfterPartId, bool QuoteApprovalRequired = false);
