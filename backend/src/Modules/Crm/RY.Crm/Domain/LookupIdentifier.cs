namespace RY.Crm.Domain;

internal static class LookupIdentifier
{
    internal static string Digits(string text) => string.Concat(text.Select(c => c switch
    {
        >= '\u06f0' and <= '\u06f9' => (char)('0' + c - '\u06f0'),
        >= '\u0660' and <= '\u0669' => (char)('0' + c - '\u0660'),
        _ => c
    }));

    internal static Guid? CustomerId(string text) => Guid.TryParseExact(Digits(text.Trim()), "D", out var id) && id != Guid.Empty ? id : null;

    internal static string? Mobile(string text)
    {
        var value = Digits(string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '-')));
        foreach (var prefix in new[] { "+98", "0098", "98" })
        {
            if (!value.StartsWith(prefix, StringComparison.Ordinal)) continue;
            value = "0" + value[prefix.Length..];
            break;
        }
        return value.Length == 11 && value.StartsWith("09", StringComparison.Ordinal) && value.All(char.IsAsciiDigit)
            ? "+98" + value[1..] : null;
    }
}
