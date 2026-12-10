namespace RepairTwin.Core;

public enum DeviceAppearance
{
    NotInspected = 1,
    NoVisibleDamage = 2,
    VisibleWear = 3,
    VisibleDamage = 4
}

public sealed record IntakeConditionInput(DeviceAppearance Appearance, string? Accessories, string? Note);

public sealed class IntakeCondition
{
    public const int AccessoriesLimit = 300;
    public const int NoteLimit = 700;

    private IntakeCondition(DeviceAppearance appearance, string? accessories, string? note)
    {
        Appearance = appearance;
        Accessories = accessories;
        Note = note;
    }

    public int ServiceRequestId { get; private set; }
    public DeviceAppearance Appearance { get; private set; }
    public string? Accessories { get; private set; }
    public string? Note { get; private set; }

    public static IntakeCondition Capture(IntakeConditionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Appearance))
        {
            throw new ArgumentException("Cihazın fiziksel durumunu seçin.");
        }
        var accessories = TextField.Optional(input.Accessories, AccessoriesLimit, nameof(input.Accessories));
        var note = TextField.Optional(input.Note, NoteLimit, nameof(input.Note));
        if (input.Appearance == DeviceAppearance.VisibleDamage && note is null)
        {
            throw new ArgumentException("Gözle görülen hasarın yerini ve ne olduğunu yazın.");
        }
        return new IntakeCondition(input.Appearance, accessories, note);
    }
}
