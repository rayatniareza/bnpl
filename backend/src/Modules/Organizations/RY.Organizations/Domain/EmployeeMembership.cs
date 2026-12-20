namespace RY.Organizations.Domain;

internal sealed record EmployeeProfile
{
    public string EmployeeNumber { get; init; } = "";
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Mobile { get; init; } = "";
    public string? NationalId { get; init; }
    public string? Department { get; init; }
    public string? Position { get; init; }
    public DateOnly? EmploymentStartDate { get; init; }
    public DateOnly? EmploymentEndDate { get; init; }
    public Guid? ProgramId { get; init; }
    public long? ConfiguredCeilingRial { get; init; }
}

internal sealed class EmployeeMembership : OrganizationRecord
{
    private EmployeeMembership() { }
    public EmployeeMembership(Guid organizationId, EmployeeProfile profile, LinkingStatus linkingStatus, DateTimeOffset now)
    {
        OrganizationId = organizationId;
        Profile = profile;
        SetInvitation(linkingStatus);
        Initialize(now);
    }

    public Guid OrganizationId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public EmployeeProfile Profile { get; private set; } = null!;
    public MembershipStatus MembershipStatus { get; private set; }
    public LinkingStatus LinkingStatus { get; private set; }

    public bool Matches(string mobile, string nationalId) => Profile.Mobile == mobile && Profile.NationalId == nationalId;
    public bool CanInvite => MembershipStatus is MembershipStatus.Invited or MembershipStatus.PendingVerification &&
        LinkingStatus is LinkingStatus.Unlinked or LinkingStatus.PendingCustomerConfirmation && CustomerId is null;
    public bool EmployedOn(DateOnly date) => (Profile.EmploymentStartDate is null || Profile.EmploymentStartDate <= date) &&
        (Profile.EmploymentEndDate is null || date <= Profile.EmploymentEndDate);

    public bool Edit(EmployeeProfile profile, LinkingStatus linkingStatus, DateTimeOffset now)
    {
        if (MembershipStatus == MembershipStatus.Terminated || CustomerId is not null &&
            (Profile.Mobile != profile.Mobile || Profile.NationalId != profile.NationalId)) return false;
        Profile = profile;
        if (CustomerId is null && MembershipStatus != MembershipStatus.Suspended) SetInvitation(linkingStatus);
        Touch(now);
        return true;
    }

    public bool Confirm(Guid customerId, string mobile, string nationalId, DateTimeOffset now)
    {
        if (!CanInvite || customerId == Guid.Empty || !Matches(mobile, nationalId)) return false;
        CustomerId = customerId;
        LinkingStatus = LinkingStatus.Linked;
        MembershipStatus = MembershipStatus.Active;
        Touch(now);
        return true;
    }

    public bool Review(LinkingStatus status, DateTimeOffset now)
    {
        if (CustomerId is not null || MembershipStatus is MembershipStatus.Terminated or MembershipStatus.Suspended || status == LinkingStatus.Linked)
            return false;
        SetInvitation(status);
        Touch(now);
        return true;
    }

    public bool Transition(string action, LinkingStatus currentMatch, DateTimeOffset now)
    {
        switch (action, MembershipStatus)
        {
            case ("suspend", MembershipStatus.Invited or MembershipStatus.PendingVerification or MembershipStatus.Active):
                MembershipStatus = MembershipStatus.Suspended; break;
            case ("reactivate", MembershipStatus.Suspended):
                if (CustomerId is null) SetInvitation(LinkingStatus == LinkingStatus.Conflict ? LinkingStatus.Conflict : currentMatch);
                else MembershipStatus = MembershipStatus.Active;
                break;
            case ("terminate", not MembershipStatus.Terminated): MembershipStatus = MembershipStatus.Terminated; break;
            default: return false;
        }
        Touch(now);
        return true;
    }

    private void SetInvitation(LinkingStatus status)
    {
        LinkingStatus = status;
        MembershipStatus = status == LinkingStatus.Unlinked ? MembershipStatus.Invited : MembershipStatus.PendingVerification;
    }
}
