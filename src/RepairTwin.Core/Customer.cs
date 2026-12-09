namespace RepairTwin.Core;

public sealed class Customer(string name, string? phone = null)
{
    public const int NameLimit = 100;
    public const int PhoneLimit = 32;

    public int Id { get; private set; }
    public string Name { get; private set; } = TextField.Required(name, NameLimit, nameof(name));
    public string? Phone { get; private set; } = TextField.Optional(phone, PhoneLimit, nameof(phone));
}
