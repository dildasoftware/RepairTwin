namespace RepairTwin.Core;

public sealed class Device
{
    public const int ModelLimit = 120;
    public const int SerialNumberLimit = 80;

    public Device(int customerId, string model, string? serialNumber = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(customerId);

        CustomerId = customerId;
        Model = TextField.Required(model, ModelLimit, nameof(model));
        SerialNumber = TextField.Optional(serialNumber, SerialNumberLimit, nameof(serialNumber));
    }

    public int Id { get; private set; }
    public int CustomerId { get; private set; }
    public string Model { get; private set; }
    public string? SerialNumber { get; private set; }

    public void UpdateDetails(string model, string? serialNumber)
    {
        var updatedModel = TextField.Required(model, ModelLimit, nameof(model));
        var updatedSerialNumber = TextField.Optional(serialNumber, SerialNumberLimit, nameof(serialNumber));
        Model = updatedModel;
        SerialNumber = updatedSerialNumber;
    }
}
