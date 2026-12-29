using System.Text.Json.Serialization;
using RY.Customers.Domain;

namespace RY.Customers.Application;

internal sealed record Page<T>(T[] Items, int Total, [property: JsonPropertyName("page")] int Number, int PageSize);
internal sealed record Metrics(int TotalCustomers, int RegisteredToday, int PendingKyc, int ApprovedKyc, int SuspendedCustomers);
internal sealed record ActivityView(Guid Id, string Action, DateTimeOffset OccurredAt, Guid ActorId,
    string? PreviousStatus, string? Status, string? Reason);
internal sealed record Onboarding(string[] CompletedFields, string[] MissingFields, int Percentage, string NextAction)
{
    public static Onboarding For(Customer c)
    {
        var fields = new Dictionary<string, bool>
        {
            ["mobile"] = true, ["firstName"] = c.Person.FirstName != null, ["lastName"] = c.Person.LastName != null,
            ["nationalId"] = c.Person.NationalId != null, ["birthDate"] = c.Person.BirthDate != null
        };
        var next = !c.Person.Complete ? "CompleteProfile" : c.KycStatus switch
        {
            Verification.NotStarted => "StartKyc",
            Verification.Draft => c.Current?.Ready == true ? "Submit" : "UploadDocuments",
            Verification.Approved => "Completed",
            Verification.Rejected or Verification.ChangesRequested => "Revise",
            _ => "WaitForReview"
        };
        var done = fields.Where(x => x.Value).Select(x => x.Key).ToArray();
        return new(done, fields.Keys.Except(done).ToArray(), 100 * done.Length / fields.Count, next);
    }
}

internal sealed record CustomerView(Guid Id, string CustomerNumber, string Mobile, string? FirstName,
    string? LastName, string? NationalId, DateOnly? BirthDate, string? Email, string? PostalCode, string? Province,
    string? City, string? Address, string Status, string KycStatus, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? VerifiedAt, int Version, Onboarding Onboarding, DocumentView[] Documents, KycView[] History)
{
    public static CustomerView For(Customer c, bool self = false, bool sensitive = false, bool documents = false, bool history = false)
    {
        bool details = self || sensitive;
        return new(c.Id, c.CustomerNumber, details ? c.Mobile : MaskMobile(c.Mobile),
            c.Person.FirstName, c.Person.LastName, National(c.Person, sensitive), details ? c.Person.BirthDate : null,
            details ? c.Email : null, details ? c.PostalCode : null, details ? c.Province : null,
            details ? c.City : null, details ? c.Address : null, c.Status.ToString(), c.KycStatus.ToString(),
            c.CreatedAt, c.UpdatedAt, c.VerifiedAt, c.Version, Onboarding.For(c),
            documents ? DocumentView.Latest(c.Current) : [], history ? KycView.HistoryFor(c, documents, sensitive) : []);
    }

    internal static string MaskMobile(string mobile) => mobile[..5] + "*****" + mobile[^3..];

    internal static string? National(PersonalInfo p, bool sensitive) => sensitive || p.NationalId == null
        ? p.NationalId : "*******" + p.NationalId[^3..];
}

internal sealed record DocumentView(Guid Id, string DocumentType, string ContentType, int SizeBytes,
    DateTimeOffset UploadedAt, int Version, string ReviewStatus, string? ReviewReason, DateTimeOffset? ReviewedAt)
{
    public static DocumentView For(CustomerDocument d) => new(d.Id, d.DocumentType.ToString(), d.ContentType,
        d.SizeBytes, d.UploadedAt, d.Version, d.ReviewStatus.ToString(), d.ReviewReason, d.ReviewedAt);
    public static DocumentView[] Latest(KycApplication? a) => a?.Latest.Select(For).ToArray() ?? [];
}

internal sealed record KycView(Guid? Id, Guid CustomerId, string CustomerNumber, string? FirstName, string? LastName,
    string? NationalId, DateOnly? BirthDate, string Status, int ApplicationVersion, string VerificationMode,
    DateTimeOffset? SubmittedAt, DateTimeOffset? ReviewedAt, Guid? AssignedReviewerId, DateTimeOffset? DecidedAt,
    string? CustomerVisibleMessage, string? DecisionReasonCode, DocumentView[] Documents, int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InternalReviewNotes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] KycView[]? History,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? HasOpenFollowUp = null)
{
    public static KycView For(Customer c, KycApplication? a, bool self = false, bool documents = false,
        bool sensitive = false, bool notes = false, bool history = false)
    {
        var p = a?.Snapshot ?? c.Person;
        return new(a?.Id, c.Id, c.CustomerNumber, p.FirstName, p.LastName, CustomerView.National(p, sensitive),
            self || sensitive ? p.BirthDate : null, (a?.Status ?? Verification.NotStarted).ToString(),
            a?.ApplicationVersion ?? 0, a?.VerificationMode ?? "DevelopmentManualReview", a?.SubmittedAt,
            a?.ReviewedAt, self ? null : a?.AssignedReviewerId, a?.DecidedAt, a?.CustomerVisibleMessage,
            a?.DecisionReasonCode, self || documents ? DocumentView.Latest(a) : [], a?.Version ?? 0,
            notes && !self ? a?.InternalReviewNotes : null, history ? HistoryFor(c, documents, sensitive, notes, self) : null);
    }

    public static KycView[] HistoryFor(Customer c, bool documents = false, bool sensitive = false, bool notes = false,
        bool self = false) => c.Applications.Where(x => self || x.SubmittedAt != null)
        .OrderByDescending(x => x.ApplicationVersion).Select(a => For(c, a, self, documents, sensitive, notes)).ToArray();
}
