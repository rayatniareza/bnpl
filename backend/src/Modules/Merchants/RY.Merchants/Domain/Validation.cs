using System.Globalization;
using System.Net.Mail;
using System.Text;

namespace RY.Merchants.Domain;

internal sealed class MerchantRule(string code, int status = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

internal static class Rules
{
    public static void Require(bool ok, string code, int status = 400)
    {
        if (!ok) throw new MerchantRule(code, status);
    }

    public static void State(bool ok, string code) => Require(ok, code, 409);
    public static void Version(long? expected, long actual) => State(expected is null || expected == actual, "merchant.version_conflict");
    public static string Reason(string? value) => Text(value, 500, "reason");

    public static string? Optional(string? value, int max, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        Require(value.Length <= max * 4, "merchant.invalid_" + field);
        var result = Localize(value.Trim()).Normalize(NormalizationForm.FormC);
        Require(result.Length <= max && !result.Any(c => char.IsControl(c) || c is '\u202a' or '\u202b' or '\u202c' or '\u202d' or '\u202e' or >= '\u2066' and <= '\u2069'), "merchant.invalid_" + field);
        return result;
    }

    public static string Text(string? value, int max, string field) => Optional(value, max, field) ?? throw new MerchantRule("merchant.invalid_" + field);

    public static string Localize(string value) => string.Concat(value.Select(c => c switch
    {
        >= '\u06f0' and <= '\u06f9' => (char)('0' + c - '\u06f0'),
        >= '\u0660' and <= '\u0669' => (char)('0' + c - '\u0660'),
        '\u064a' or '\u0649' => '\u06cc', '\u0643' => '\u06a9', _ => c
    }));

    public static T EnumValue<T>(string? value, string field) where T : struct, Enum =>
        value is not null && Enum.TryParse<T>(value, true, out var result) &&
        result.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)
            ? result : throw new MerchantRule("merchant.invalid_" + field);

    public static string Identifier(string? value, MerchantType type)
    {
        var id = Text(value, 32, "national_identifier");
        Require(id.Length == (type == MerchantType.Individual ? 10 : 11) && id.All(char.IsAsciiDigit) && id.Distinct().Count() > 1, "merchant.invalid_national_identifier");
        if (type == MerchantType.Individual)
        {
            var sum = id.Take(9).Select((c, i) => (c - '0') * (10 - i)).Sum() % 11;
            Require(id[9] - '0' == (sum < 2 ? sum : 11 - sum), "merchant.invalid_national_identifier");
        }
        else
        {
            int[] weights = [29, 27, 23, 19, 17, 29, 27, 23, 19, 17];
            var remainder = id.Take(10).Select((c, i) => (c - '0' + id[9] - '0' + 2) * weights[i]).Sum() % 11;
            Require(id[10] - '0' == remainder % 10, "merchant.invalid_national_identifier");
        }
        return id;
    }

    public static string? Mobile(string? value)
    {
        var phone = Optional(value, 40, "mobile");
        if (phone is null) return null;
        phone = string.Concat(phone.Where(c => !char.IsWhiteSpace(c) && c != '-'));
        if (phone.StartsWith("0098", StringComparison.Ordinal)) phone = "+98" + phone[4..];
        else if (phone.StartsWith("98", StringComparison.Ordinal)) phone = "+" + phone;
        else if (phone.StartsWith('0')) phone = "+98" + phone[1..];
        Require(phone.Length == 13 && phone.StartsWith("+989", StringComparison.Ordinal) && phone[3..].All(char.IsAsciiDigit), "merchant.invalid_mobile");
        return phone;
    }

    public static string Code(string? value, string field)
    {
        var code = Text(value, 32, field).ToUpperInvariant();
        Require(code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'), "merchant.invalid_" + field);
        return code;
    }

    public static string? PostalCode(string? value)
    {
        var code = Optional(value, 10, "postal_code");
        Require(code is null || (code.Length == 10 && code.All(char.IsAsciiDigit)), "merchant.invalid_postal_code");
        return code;
    }

    public static string? Email(string? value)
    {
        var email = Optional(value, 254, "email");
        Require(email is null || (MailAddress.TryCreate(email, out var address) && address.Address == email), "merchant.invalid_email");
        return email;
    }

    public static string? Website(string? value)
    {
        var url = Optional(value, 500, "website");
        Require(url is null || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0), "merchant.invalid_website");
        return url;
    }

    public static string[] Origins(string[]? values)
    {
        if (values is null) return [];
        Require(values.Length <= 20, "merchant.invalid_allowed_origins");
        return values.Select(value =>
        {
            var origin = Website(value);
            if (origin is null || !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.Host.Contains('*'))
                throw new MerchantRule("merchant.invalid_allowed_origins");
            return uri.GetLeftPart(UriPartial.Authority);
        }).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    public static long Rial(string? text) => text is not null && text.Length <= 19 && text.All(char.IsAsciiDigit) &&
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            ? amount : throw new MerchantRule("merchant.invalid_amount_rial");

    public static string Iban(string? value)
    {
        var compact = string.Concat(Text(value, 80, "iban").Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        if (compact.Length == 24 && compact.All(char.IsAsciiDigit)) compact = "IR" + compact;
        Require(compact.Length == 26 && compact.StartsWith("IR", StringComparison.Ordinal) && compact[2..].All(char.IsAsciiDigit), "merchant.invalid_iban");
        Require(int.Parse(compact.AsSpan(2, 2), CultureInfo.InvariantCulture) is >= 2 and <= 98, "merchant.invalid_iban");
        var remainder = 0;
        foreach (var c in compact[4..] + "1827" + compact[2..4]) remainder = (remainder * 10 + c - '0') % 97;
        Require(remainder == 1, "merchant.invalid_iban");
        return compact;
    }

    public static string? Mask(string? text, int visible = 4) => text is null ? null : "••••" + (text.Length > visible ? text[^visible..] : "");
}
