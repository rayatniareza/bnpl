namespace RY.Organizations.Domain;

internal sealed record ProgramTerms
{
    public string ProgramCode { get; init; } = "";
    public string ProgramName { get; init; } = "";
    public string? Description { get; init; }
    public long DefaultEmployeeCeilingRial { get; init; }
    public long MaximumEmployeeCeilingRial { get; init; }
    public long AggregateProgramCeilingRial { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public string? EligibilityDescription { get; init; }

    public bool Compatible(AgreementTerms parent) => EffectiveFrom != default && Dates.Valid(EffectiveFrom, EffectiveTo) &&
        EffectiveFrom >= parent.EffectiveFrom && (parent.EffectiveTo is null || EffectiveTo is { } to && to <= parent.EffectiveTo) &&
        DefaultEmployeeCeilingRial > 0 && DefaultEmployeeCeilingRial <= MaximumEmployeeCeilingRial &&
        DefaultEmployeeCeilingRial <= parent.DefaultEmployeeCeilingRial &&
        MaximumEmployeeCeilingRial <= AggregateProgramCeilingRial && AggregateProgramCeilingRial <= parent.AggregateExposureCeilingRial;
}

internal sealed class OrganizationProgram : OrganizationRecord
{
    private OrganizationProgram() { }
    public OrganizationProgram(Guid organizationId, Guid contractId, ProgramTerms terms, DateTimeOffset now)
    {
        OrganizationId = organizationId;
        OrganizationContractId = contractId;
        Terms = terms;
        Initialize(now);
    }

    public Guid OrganizationId { get; private set; }
    public Guid OrganizationContractId { get; private set; }
    public ProgramTerms Terms { get; private set; } = null!;
    public ProgramStatus Status { get; private set; }

    public bool Edit(Guid contractId, ProgramTerms terms, DateTimeOffset now)
    {
        if (Status != ProgramStatus.Draft) return false;
        OrganizationContractId = contractId;
        Terms = terms;
        Touch(now);
        return true;
    }

    public bool Transition(string action, DateOnly today, DateTimeOffset now)
    {
        switch (action, Status)
        {
            case ("activate", ProgramStatus.Draft or ProgramStatus.Suspended) when Terms.EffectiveTo is null || today < Terms.EffectiveTo:
                Status = ProgramStatus.Active; break;
            case ("suspend", ProgramStatus.Active): Status = ProgramStatus.Suspended; break;
            case ("expire", ProgramStatus.Draft or ProgramStatus.Active or ProgramStatus.Suspended): Status = ProgramStatus.Expired; break;
            default: return false;
        }
        Touch(now);
        return true;
    }
}
