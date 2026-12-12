namespace RepairTwin.Core;

public sealed class StockPart
{
    public const int CodeLimit = 32;
    public const int NameLimit = 120;
    public const int StockLimit = 1_000_000;

    public StockPart(string code, string name)
    {
        Code = TextField.Required(code, CodeLimit, nameof(code)).ToUpperInvariant();
        Name = TextField.Required(name, NameLimit, nameof(name));
    }

    public int Id { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public int OnHand { get; private set; }
    public int Reserved { get; private set; }
    public int Available => OnHand - Reserved;
    public int? ReorderThreshold { get; private set; }
    public bool NeedsReorder => ReorderThreshold is int threshold && Available <= threshold;

    public void SetReorderThreshold(int? threshold)
    {
        if (threshold is < 0 or > StockLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), $"İkmal eşiği 0 ile {StockLimit} arasında olmalıdır.");
        }

        ReorderThreshold = threshold;
    }

    public void Receive(int quantity)
    {
        ValidateQuantity(quantity);
        if (quantity > StockLimit - OnHand)
        {
            throw new InvalidOperationException("İşlem parçanın stok sınırını aşar.");
        }
        OnHand += quantity;
    }

    internal void Reserve(int quantity)
    {
        if (Available < quantity)
        {
            throw new InvalidOperationException($"Yetersiz stok. Kullanılabilir adet {Available}.");
        }
        Reserved += quantity;
    }

    internal void Release(int quantity)
    {
        if (Reserved < quantity)
        {
            throw new InvalidOperationException("Parçanın toplam rezervasyonu yetersiz.");
        }
        Reserved -= quantity;
    }

    internal void Consume(int quantity)
    {
        Release(quantity);
        OnHand -= quantity;
    }

    internal static void ValidateQuantity(int quantity)
    {
        if (quantity is < 1 or > StockLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), $"Adet 1 ile {StockLimit} arasında olmalıdır.");
        }
    }
}
