namespace RepairTwin.Application;

/// <summary>
/// Doğrulama hatalarının metnini kullanıcıya gösterilecek hale getirir.
/// .NET, parametre adı verilmiş hatalara "(Parameter 'endsOn')" gibi teknik bir ek koyar; bu ek ekranda gösterilmez.
/// </summary>
public static class UserMessage
{
    public static string From(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error is not ArgumentException argument || string.IsNullOrEmpty(argument.ParamName))
        {
            return error.Message;
        }

        var message = argument.Message;
        var actualValueLine = message.IndexOf(Environment.NewLine, StringComparison.Ordinal);
        if (actualValueLine >= 0 && error is ArgumentOutOfRangeException { ActualValue: not null })
        {
            message = message[..actualValueLine];
        }

        // Ek, çalışma ortamının diline göre yazıldığı için aynı biçim burada üretilip karşılaştırılır.
        var suffix = new ArgumentException(string.Empty, argument.ParamName).Message.Trim();
        return message.EndsWith(suffix, StringComparison.Ordinal)
            ? message[..^suffix.Length].TrimEnd()
            : message;
    }
}
