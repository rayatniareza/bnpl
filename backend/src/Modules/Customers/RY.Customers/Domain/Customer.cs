namespace RY.Customers.Domain;

internal enum AccountStatus { PendingOnboarding, Active, Suspended }
internal enum Verification { NotStarted, Draft, Submitted, UnderReview, ChangesRequested, Approved, Rejected }
internal enum Review { Pending, Approved, Rejected, ReplacementRequested }
internal enum DocumentType { NationalCardFront, NationalCardBack }

internal sealed class Customer
{
    private Customer() { }
    public Customer(Guid identityId, string mobile, string number, DateTimeOffset now)
    {
        IdentityId = identityId;
        Mobile = mobile;
        CustomerNumber = number;
        UpdatedAt = CreatedAt = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid IdentityId { get; private set; }
    public string CustomerNumber { get; private set; } = null!;
    public string Mobile { get; private set; } = null!;
    public PersonalInfo Person { get; private set; } = new(null, null, null, null);
    public string? Email { get; private set; }
    public string? PostalCode { get; private set; }
    public string? Province { get; private set; }
    public string? City { get; private set; }
    public string? Address { get; private set; }
    public AccountStatus Status { get; private set; }
    public Verification KycStatus { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public string? VerifiedNationalId { get; private set; }
    public int Version { get; private set; } = 1;
    public List<KycApplication> Applications { get; } = [];
    public KycApplication? Current => Applications.MaxBy(x => x.ApplicationVersion);

    public bool Edit(PersonalInfo person, string? email, string? postalCode, string? province, string? city,
        string? address, DateTimeOffset now)
    {
        if (Status == AccountStatus.Suspended || Person != person &&
            KycStatus is Verification.Submitted or Verification.UnderReview) return false;
        if (Person != person && KycStatus == Verification.Approved)
        {
            if (!person.Complete) return false;
            var revision = new KycApplication(this, person, now, true);
            Applications.Add(revision);
            KycStatus = revision.Status;
            VerifiedAt = null;
        }
        if (KycStatus == Verification.Draft) Current!.UpdateDraft(person);
        Person = person;
        Email = email;
        PostalCode = postalCode;
        Province = province;
        City = city;
        Address = address;
        return Touch(now);
    }

    public bool SetSuspended(bool suspended, string? reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason) || suspended == (Status == AccountStatus.Suspended)) return false;
        Status = suspended ? AccountStatus.Suspended : AccountStatus.PendingOnboarding;
        return Touch(now);
    }

    public bool Start(DateTimeOffset now)
    {
        if (Status == AccountStatus.Suspended || KycStatus is not (Verification.NotStarted or
            Verification.Rejected or Verification.ChangesRequested)) return false;
        Applications.Add(new KycApplication(this, Person, now));
        return Touch(now);
    }

    public bool Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
        KycStatus = Current?.Status ?? Verification.NotStarted;
        if (KycStatus == Verification.Approved) VerifiedAt ??= now;
        VerifiedNationalId = KycStatus == Verification.Approved ? Person.NationalId : null;
        if (Status != AccountStatus.Suspended)
            Status = KycStatus == Verification.Approved ? AccountStatus.Active : AccountStatus.PendingOnboarding;
        return true;
    }
}

internal sealed record CustomerActivity(Guid Id, Guid CustomerId, Guid ActorId, Guid CorrelationId,
    string Action, string? PreviousStatus, string? Status, string? Reason, DateTimeOffset OccurredAt);
