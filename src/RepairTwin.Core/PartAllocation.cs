namespace RepairTwin.Core;

public enum PartMovementKind
{
    Receipt = 1,
    Reservation = 2,
    Release = 3,
    Consumption = 4,
    Return = 5
}

public sealed class PartAllocation(int workOrderId, int stockPartId)
{
    public int WorkOrderId { get; private set; } = workOrderId;
    public int StockPartId { get; private set; } = stockPartId;
    public int Reserved { get; private set; }
    public int Used { get; private set; }

    public void Apply(StockPart part, PartMovementKind kind, int quantity)
    {
        StockPart.ValidateQuantity(quantity);
        if (part.Id != StockPartId || part.Id <= 0)
        {
            throw new InvalidOperationException("Parça bu stok kaydına ait değil.");
        }

        switch (kind)
        {
            case PartMovementKind.Reservation:
                part.Reserve(quantity);
                Reserved += quantity;
                break;
            case PartMovementKind.Release:
                RequireReservation(quantity);
                part.Release(quantity);
                Reserved -= quantity;
                break;
            case PartMovementKind.Consumption:
                RequireReservation(quantity);
                var used = checked(Used + quantity);
                part.Consume(quantity);
                Reserved -= quantity;
                Used = used;
                break;
            case PartMovementKind.Return:
                if (Used < quantity)
                {
                    throw new InvalidOperationException("İade adedi bu iş emrinde kullanılan adedi aşamaz.");
                }
                part.Receive(quantity);
                Used -= quantity;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), "Geçerli bir iş emri stok hareketi seçin.");
        }
    }

    private void RequireReservation(int quantity)
    {
        if (Reserved < quantity)
        {
            throw new InvalidOperationException("İş emrindeki ayrılmış adet bu işlem için yetersiz.");
        }
    }
}

public sealed class PartStockMovement(int stockPartId, int? workOrderId, PartMovementKind kind, int quantity, DateTimeOffset recordedAt)
{
    public int Id { get; private set; }
    public int StockPartId { get; private set; } = stockPartId;
    public int? WorkOrderId { get; private set; } = workOrderId;
    public PartMovementKind Kind { get; private set; } = kind;
    public int Quantity { get; private set; } = quantity;
    public DateTimeOffset RecordedAt { get; private set; } = recordedAt.ToUniversalTime();
}
