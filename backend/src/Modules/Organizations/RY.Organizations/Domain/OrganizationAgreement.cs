namespace RY.Organizations.Domain;

internal sealed record AgreementTerms
{
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public int MaximumEmployees { get; init; }
    public long AggregateExposureCeilingRial { get; init; }
    public long DefaultEmployeeCeilingRial { get; init; }
    public Guarantee GuaranteeType { get; init; }
    public Responsibility RepaymentResponsibility { get; init; }
    public Funding FundingResponsibility { get; init; }
    public Guid? ContractDocumentId { get; init; }

    public bool Valid => EffectiveFrom != default && Dates.Valid(EffectiveFrom, EffectiveTo) && MaximumEmployees > 0 &&
        AggregateExposureCeilingRial > 0 && DefaultEmployeeCeilingRial > 0 &&
        DefaultEmployeeCeilingRial <= AggregateExposureCeilingRial;
    public bool Overlaps(AgreementTerms other) =>
        Dates.Overlaps(EffectiveFrom, EffectiveTo, other.EffectiveFrom, other.EffectiveTo);
}

internal static class Dates
{
    // Effective periods are half-open; employment end dates are inclusive.
    public static bool Valid(DateOnly from, DateOnly? to) => to is null || from < to;
    public static bool Contains(DateOnly from, DateOnly? to, DateOnly date) => from <= date && (to is null || date < to);
    public static bool Overlaps(DateOnly a, DateOnly? b, DateOnly c, DateOnly? d) =>
        (b is null || c < b) && (d is null || a < d);
}

internal sealed class OrganizationAgreement : OrganizationRecord
{
    private OrganizationAgreement() { }
    public OrganizationAgreement(Guid organizationId, string contractNumber, int revision, AgreementTerms terms, DateTimeOffset now)
    {
        OrganizationId = organizationId;
        ContractNumber = contractNumber;
        Revision = revision;
        Terms = terms;
        Initialize(now);
    }

    public Guid OrganizationId { get; private set; }
    public string ContractNumber { get; private set; } = null!;
    public int Revision { get; private set; }
    public AgreementTerms Terms { get; private set; } = null!;
    public AgreementStatus Status { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAtUtc { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public DateOnly? ActivatedOn { get; private set; }

    public bool Edit(AgreementTerms terms, DateTimeOffset now)
    {
        if (Status != AgreementStatus.Draft || !terms.Valid) return false;
        Terms = terms;
        Touch(now);
        return true;
    }

    public bool Transition(string action, Guid actor, DateOnly today, DateTimeOffset now)
    {
        switch (action, Status)
        {
            case ("approve", AgreementStatus.Draft) when actor != Guid.Empty && Terms.Valid &&
                    (Terms.EffectiveTo is null || today < Terms.EffectiveTo):
                Status = AgreementStatus.Approved; ApprovedBy = actor; ApprovedAtUtc = now; break;
            case ("activate", AgreementStatus.Approved) when Terms.EffectiveTo is null || today < Terms.EffectiveTo:
                Status = AgreementStatus.Active; ActivatedOn = today; break;
            case ("expire", AgreementStatus.Approved or AgreementStatus.Active):
                Status = AgreementStatus.Expired; ClosedOn = today; break;
            default: return false;
        }
        Touch(now);
        return true;
    }

    public bool AppliesOn(DateOnly date) => ActivatedOn is { } activated && activated <= date &&
        (ClosedOn is null || date < ClosedOn) && Dates.Contains(Terms.EffectiveFrom, Terms.EffectiveTo, date);
}
