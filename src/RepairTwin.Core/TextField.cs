namespace RepairTwin.Core;

internal static class TextField
{
    public static string Required(string value, int maxLength, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return TrimAndCheckLength(value, maxLength, parameterName);
    }

    public static string? Optional(string? value, int maxLength, string parameterName) =>
        string.IsNullOrWhiteSpace(value) ? null : TrimAndCheckLength(value, maxLength, parameterName);

    private static string TrimAndCheckLength(string value, int maxLength, string parameterName)
    {
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Bu alana en fazla {maxLength} karakter girilebilir.", parameterName);
        }

        return trimmed;
    }
}
