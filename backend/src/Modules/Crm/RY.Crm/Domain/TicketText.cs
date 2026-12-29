using System.Text;
using System.Text.RegularExpressions;

namespace RY.Crm.Domain;

internal sealed class TicketRuleException(string code, bool isConflict = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool IsConflict { get; } = isConflict;
}

internal static partial class TicketText
{
    public const int SubjectMax = 160;
    public const int BodyMax = 4000;
    public const int ReasonMax = 500;
    public const int ResolutionCodeMax = 50;
    public const int CategoryCodeMax = 50;
    public const int CategoryLabelMax = 100;

    public static string Subject(string? value) => Plain(value, SubjectMax, "invalid_subject");
    public static string Body(string? value) => Plain(value, BodyMax, "invalid_body", multiline: true);
    public static string Reason(string? value) => Plain(value, ReasonMax, "invalid_reason", multiline: true);
    public static string CategoryLabel(string? value) => Plain(value, CategoryLabelMax, "invalid_category_label");
    public static string CategoryCode(string? value) => Code(value, CategoryCodeMax, "invalid_category_code");
    public static string ResolutionCode(string? value) => Code(value, ResolutionCodeMax, "invalid_resolution_code");

    private static string Plain(string? value, int max, string error, bool multiline = false)
    {
        if (value is null || value.Any(c =>
                (char.IsControl(c) || c is '\u2028' or '\u2029') && !(multiline && c is '\r' or '\n' or '\t')))
            throw new TicketRuleException(error);

        string normalized;
        try
        {
            normalized = value.ReplaceLineEndings("\n").Trim().Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            throw new TicketRuleException(error);
        }
        if (normalized.Length is 0 || normalized.Length > max || TagStart().IsMatch(normalized))
            throw new TicketRuleException(error);
        return normalized;
    }

    private static string Code(string? value, int max, string error)
    {
        var normalized = Plain(value, max, error);
        if (!StableCode().IsMatch(normalized))
            throw new TicketRuleException(error);
        return normalized;
    }

    [GeneratedRegex("<[!?]|</?[A-Za-z]", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex TagStart();

    [GeneratedRegex("\\A[A-Za-z0-9][A-Za-z0-9_-]*\\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex StableCode();
}
