namespace RY.Organizations.Domain;

internal enum OrganizationStatus { Draft, PendingReview, Active, Suspended, Rejected }
internal enum AgreementStatus { Draft, Approved, Active, Expired }
internal enum ProgramStatus { Draft, Active, Suspended, Expired }
internal enum MembershipStatus { Invited, PendingVerification, Active, Suspended, Terminated }
internal enum LinkingStatus { Unlinked, PendingCustomerConfirmation, Linked, Conflict }
internal enum Guarantee { None, OrganizationGuarantee, PayrollDeductionAgreement, IndividualGuarantee, MixedGuarantee }
internal enum Responsibility { Employee, Organization, Shared }
internal enum Funding { Platform, Organization, Shared }

internal abstract class OrganizationRecord
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public int Version { get; private set; } = 1;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    protected void Initialize(DateTimeOffset now) => CreatedAtUtc = UpdatedAtUtc = now;
    protected void Touch(DateTimeOffset now) { UpdatedAtUtc = now; Version = checked(Version + 1); }
}

internal sealed record OrganizationProfile
{
    public string LegalName { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string NationalIdentifier { get; init; } = "";
    public string? RegistrationNumber { get; init; }
    public string? EconomicCode { get; init; }
    public string? OrganizationType { get; init; }
    public string? Industry { get; init; }
    public string? RepresentativeName { get; init; }
    public string? RepresentativeMobile { get; init; }
    public string? ContactPhone { get; init; }
    public string? Email { get; init; }
    public string? Province { get; init; }
    public string? City { get; init; }
    public string? Address { get; init; }
    public string? PostalCode { get; init; }
    public Guid? MerchantId { get; init; }
}

internal sealed class Organization : OrganizationRecord
{
    private Organization() { }
    public Organization(string number, OrganizationProfile profile, DateTimeOffset now)
    {
        Number = number;
        Profile = profile;
        Initialize(now);
    }

    public string Number { get; private set; } = null!;
    public OrganizationProfile Profile { get; private set; } = null!;
    public OrganizationStatus Status { get; private set; }
    public string VerificationStatus { get; private set; } = "Unverified";

    public bool Edit(OrganizationProfile profile, DateTimeOffset now)
    {
        if (Status is OrganizationStatus.PendingReview ||
            Status is OrganizationStatus.Active or OrganizationStatus.Suspended && Profile.NationalIdentifier != profile.NationalIdentifier)
            return false;
        Profile = profile;
        if (Status == OrganizationStatus.Rejected) { Status = OrganizationStatus.Draft; VerificationStatus = "Unverified"; }
        Touch(now);
        return true;
    }

    public bool Transition(string action, DateTimeOffset now)
    {
        switch (action, Status)
        {
            case ("submit", OrganizationStatus.Draft): Status = OrganizationStatus.PendingReview; VerificationStatus = "PendingReview"; break;
            case ("activate", OrganizationStatus.PendingReview or OrganizationStatus.Suspended): Status = OrganizationStatus.Active; VerificationStatus = "Verified"; break;
            case ("suspend", OrganizationStatus.Active): Status = OrganizationStatus.Suspended; break;
            case ("reject", OrganizationStatus.PendingReview): Status = OrganizationStatus.Rejected; VerificationStatus = "Rejected"; break;
            default: return false;
        }
        Touch(now);
        return true;
    }
}
