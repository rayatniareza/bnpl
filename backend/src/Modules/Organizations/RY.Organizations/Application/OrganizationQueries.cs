using System.Collections.Immutable;
using RY.Organizations.Contracts;
using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal sealed class OrganizationQueries(IOrganizationsStore store) : IOrganizationQueries
{
    public Task LockForCreditEligibilityAsync(Guid organizationId, CancellationToken ct) =>
        store.LockOrganizationAsync(organizationId, ct);

    public Task<OrganizationSummary?> GetOrganizationSummary(Guid organizationId, CancellationToken ct) => store.SingleAsync(
        store.Organizations.Where(x => x.Id == organizationId).Select(x => new OrganizationSummary(x.Id, x.Number, x.Profile.DisplayName)), ct);

    public async Task<OrganizationOperationalStatus?> GetOrganizationOperationalStatus(Guid organizationId, CancellationToken ct)
    {
        var org = await store.SingleAsync(store.Organizations.Where(x => x.Id == organizationId), ct);
        return org is null ? null : new(org.Id, org.Status.ToString(), org.VerificationStatus, org.Status == OrganizationStatus.Active);
    }

    public async Task<ImmutableArray<EmployeeMembershipStatus>> GetCustomerMemberships(Guid customerId, CancellationToken ct) =>
        (await store.ListAsync(store.Employees.Where(x => x.CustomerId == customerId && x.LinkingStatus == LinkingStatus.Linked)
            .OrderBy(x => x.OrganizationId).ThenBy(x => x.Id), ct)).Select(Status).ToImmutableArray();

    public async Task<EmployeeMembershipStatus?> GetEmployeeMembershipStatus(Guid organizationId, Guid membershipId, CancellationToken ct)
    {
        var member = await store.SingleAsync(store.Employees.Where(x => x.OrganizationId == organizationId && x.Id == membershipId), ct);
        return member is null ? null : Status(member);
    }

    public async Task<OrganizationContractSnapshot?> GetApplicableOrganizationContract(Guid organizationId, DateOnly effectiveOn, CancellationToken ct)
    {
        var x = await store.SingleAsync(Applicable(organizationId, effectiveOn), ct);
        return x is null ? null : new(x.OrganizationId, x.Id, x.ContractNumber, x.Revision, x.Terms.EffectiveFrom, x.Terms.EffectiveTo,
            x.Terms.MaximumEmployees, x.Terms.AggregateExposureCeilingRial, x.Terms.DefaultEmployeeCeilingRial, x.Terms.GuaranteeType.ToString(),
            x.Terms.RepaymentResponsibility.ToString(), x.Terms.FundingResponsibility.ToString());
    }

    public async Task<ImmutableArray<EligibleProgramConfiguration>> GetEligibleProgramConfigurations(Guid organizationId, Guid customerId,
        DateOnly effectiveOn, CancellationToken ct)
    {
        var query = from e in store.Employees
                    join o in store.Organizations on e.OrganizationId equals o.Id
                    join p in store.Programs on e.Profile.ProgramId equals (Guid?)p.Id
                    join c in Applicable(organizationId, effectiveOn) on p.OrganizationContractId equals c.Id
                    where o.Id == organizationId && p.OrganizationId == o.Id && o.Status == OrganizationStatus.Active &&
                          e.CustomerId == customerId && e.MembershipStatus == MembershipStatus.Active && e.LinkingStatus == LinkingStatus.Linked &&
                          (e.Profile.EmploymentStartDate == null || e.Profile.EmploymentStartDate <= effectiveOn) &&
                          (e.Profile.EmploymentEndDate == null || effectiveOn <= e.Profile.EmploymentEndDate) &&
                          p.Status == ProgramStatus.Active && p.Terms.EffectiveFrom <= effectiveOn &&
                          (p.Terms.EffectiveTo == null || effectiveOn < p.Terms.EffectiveTo)
                    orderby p.Id, e.Id
                    select new EligibleProgramConfiguration(o.Id, e.Id, p.Id, c.Id, p.Terms.ProgramCode, p.Terms.ProgramName,
                        p.Terms.DefaultEmployeeCeilingRial, p.Terms.MaximumEmployeeCeilingRial, p.Terms.AggregateProgramCeilingRial,
                        e.Profile.ConfiguredCeilingRial, p.Terms.EffectiveFrom, p.Terms.EffectiveTo, p.Terms.EligibilityDescription);
        return (await store.ListAsync(query, ct)).ToImmutableArray();
    }

    private IQueryable<OrganizationAgreement> Applicable(Guid organizationId, DateOnly date) => store.Agreements.Where(x =>
        x.OrganizationId == organizationId && x.ActivatedOn != null && x.ActivatedOn <= date &&
        (x.ClosedOn == null || date < x.ClosedOn) && x.Terms.EffectiveFrom <= date && (x.Terms.EffectiveTo == null || date < x.Terms.EffectiveTo));
    private static EmployeeMembershipStatus Status(EmployeeMembership x) => new(x.OrganizationId, x.Id, x.CustomerId,
        x.MembershipStatus.ToString(), x.LinkingStatus.ToString(), x.Profile.EmploymentStartDate, x.Profile.EmploymentEndDate);
}
