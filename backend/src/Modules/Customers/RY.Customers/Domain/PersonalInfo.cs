using System.Globalization;
using System.Text;

namespace RY.Customers.Domain;

internal sealed record PersonalInfo(string? FirstName, string? LastName, string? NationalId, DateOnly? BirthDate)
{
    private PersonalInfo() : this(null, null, null, null) { }
    public bool Complete => FirstName != null && LastName != null && NationalId != null && BirthDate != null;
}

internal static class Iranian
{
    public static string Normalize(string value) => new(value.Trim().Normalize(NormalizationForm.FormC)
        .Select(c => c switch
        {
            >= '۰' and <= '۹' => (char)('0' + c - '۰'),
            >= '٠' and <= '٩' => (char)('0' + c - '٠'),
            'ي' or 'ى' => 'ی', 'ك' => 'ک', _ => c
        }).ToArray());

    public static bool NationalId(string text)
    {
        var id = Normalize(text);
        if (id.Length != 10 || !id.All(char.IsAsciiDigit) || id.All(c => c == id[0]) || id.AsSpan(3, 6).SequenceEqual("000000"))
            return false;
        int sum = 0;
        for (int i = 0; i < 9; i++) sum += (id[i] - '0') * (10 - i);
        var r = sum % 11;
        return id[9] - '0' == (r < 2 ? r : 11 - r);
    }

    public static bool Name(string value) => value.Length is > 0 and <= 80 && value.Any(char.IsLetter) &&
        value.All(c => char.IsLetter(c) || c is ' ' or '-' or '\u200c' or '\'' or '’' ||
                       char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark);

    public static DateOnly? Birth(string value, bool jalali, DateOnly today)
    {
        value = Normalize(value);
        DateOnly date;
        if (jalali)
        {
            var parts = value.Replace('-', '/').Split('/');
            if (parts.Length != 3 || parts[0].Length != 4 || parts.Skip(1).Any(x => x.Length is < 1 or > 2) ||
                parts.Any(x => !x.All(char.IsAsciiDigit))) return null;
            try
            {
                date = DateOnly.FromDateTime(new PersianCalendar().ToDateTime(int.Parse(parts[0]),
                    int.Parse(parts[1]), int.Parse(parts[2]), 0, 0, 0, 0));
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }
        else if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return null;
        return date <= today && date.Year >= 622 ? date : null;
    }
}
