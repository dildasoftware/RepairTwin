namespace RepairTwin.Core;

public sealed class Technician(string name, string? specialty)
{
    public const int NameLimit = 100;
    public const int SpecialtyLimit = 100;

    public int Id { get; private set; }
    public string Name { get; private set; } = TextField.Required(name, NameLimit, nameof(name));
    public string? Specialty { get; private set; } = TextField.Optional(specialty, SpecialtyLimit, nameof(specialty));
}
