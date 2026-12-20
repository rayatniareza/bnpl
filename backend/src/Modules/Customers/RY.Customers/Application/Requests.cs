using FluentValidation;
using RY.Customers.Domain;

namespace RY.Customers.Application;

internal static class BusinessDate
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
    public static DateTimeOffset Midnight(DateOnly day)
    {
        var date = day.ToDateTime(TimeOnly.MinValue);
        while (Zone.IsInvalidTime(date)) date = date.AddMinutes(1);
        return TimeZoneInfo.ConvertTimeToUtc(date, Zone);
    }
}

internal sealed record Profile(string? FirstName, string? LastName, string? NationalId, string? BirthDate,
    string? BirthDateJalali, string? Email, string? PostalCode, string? Province, string? City, string? Address, int? Version)
{
    public DateOnly? Parsed(DateOnly today) => Iranian.Birth(BirthDateJalali ?? BirthDate ?? "", BirthDateJalali != null, today);
    public static string? Clean(string? field, string? previous = null) => field is null ? previous :
        string.IsNullOrWhiteSpace(field) ? null : Iranian.Normalize(field);
}

internal sealed class ProfileValidator : AbstractValidator<Profile>
{
    public ProfileValidator(DateOnly today)
    {
        RuleFor(x => x.FirstName).Must(v => v == null || Iranian.Name(Iranian.Normalize(v)));
        RuleFor(x => x.LastName).Must(v => v == null || Iranian.Name(Iranian.Normalize(v)));
        RuleFor(x => x.NationalId).Must(v => v == null || Iranian.NationalId(v));
        RuleFor(x => x.BirthDate).Must((p, v) => v == null || p.BirthDateJalali == null && p.Parsed(today) != null);
        RuleFor(x => x.BirthDateJalali).Must((p, v) => v == null || p.Parsed(today) != null);
        RuleFor(x => x.Email).MaximumLength(254).Must(v => string.IsNullOrEmpty(v) ||
            !v.Any(char.IsWhiteSpace) && System.Net.Mail.MailAddress.TryCreate(v, out var parsed) &&
            parsed.Address == v && parsed.Host.Contains('.'));
        RuleFor(x => x.PostalCode).Must(v => string.IsNullOrWhiteSpace(v) ||
            Iranian.Normalize(v) is { Length: 10 } code && code.All(char.IsAsciiDigit) && code.Distinct().Count() > 1);
        RuleFor(x => x.Province).Must(v => string.IsNullOrWhiteSpace(v) || Iranian.Name(Iranian.Normalize(v)));
        RuleFor(x => x.City).Must(v => string.IsNullOrWhiteSpace(v) || Iranian.Name(Iranian.Normalize(v)));
        RuleFor(x => x.Address).MaximumLength(500).Must(v => v == null || v.All(c => !char.IsControl(c) || c is '\n' or '\r'));
    }
}

internal sealed record Decision(string? Reason, string? InternalReviewNotes, int? Version)
{
    public bool Valid(bool required) => (!required || !string.IsNullOrWhiteSpace(Reason)) &&
        Text(Reason, 500) && Text(InternalReviewNotes, 2000);
    private static bool Text(string? s, int max) => s == null || s.Length <= max && !s.Contains('\0');
}

internal sealed class Filters
{
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    public string? Status { get; set; }
    public string? KycStatus { get; set; }
    public string? Search { get; set; }
    public string? Sort { get; set; }
    public string? Direction { get; set; }
    public Guid? AssignedReviewerId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    internal int Number => Page ?? 1;
    internal int Size => PageSize ?? 20;
    internal int Offset => (Number - 1) * Size;
    internal bool Asc => Direction == "asc";
    internal DateTimeOffset Start => From == null ? DateTimeOffset.MinValue : BusinessDate.Midnight(From.Value);
    internal DateTimeOffset End => To == null ? DateTimeOffset.MaxValue : BusinessDate.Midnight(To.Value.AddDays(1));
    internal string Term => Iranian.Normalize(Search ?? "");
    internal bool Numeric => Term.Length > 0 && Term.All(c => char.IsAsciiDigit(c) || c is '+' or ' ');
    internal bool Valid(bool queue = false, bool activity = false) => Number is >= 1 and <= 1000000 && Size is >= 1 and <= 100 &&
        Direction is null or "asc" or "desc" && Search is not { Length: > 100 } && Search?.Contains('\0') != true &&
        From?.Year is not (< 622 or > 9998) && To?.Year is not (< 622 or > 9998) && !(From > To) &&
        (KycStatus == null || Enum.GetNames<Verification>().Contains(KycStatus)) &&
        (Status == null || (queue ? Enum.GetNames<Verification>() : Enum.GetNames<AccountStatus>()).Contains(Status)) &&
        (activity ? Sort is null or "occurredAt" : queue ? Sort is null or "status" or "submittedAt" :
            Sort is null or "createdAt" or "status" or "customerNumber");
}
