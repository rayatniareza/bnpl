using System.Collections.Immutable;

namespace RY.Organizations.Contracts;

public interface IOrganizationQueries
{
    Task<OrganizationSummary?> GetOrganizationSummary(Guid organizationId, CancellationToken ct);
    Task<OrganizationOperationalStatus?> GetOrganizationOperationalStatus(Guid organizationId, CancellationToken ct);
    Task<ImmutableArray<EmployeeMembershipStatus>> GetCustomerMemberships(Guid customerId, CancellationToken ct);
    Task<EmployeeMembershipStatus?> GetEmployeeMembershipStatus(Guid organizationId, Guid membershipId, CancellationToken ct);
    Task<OrganizationContractSnapshot?> GetApplicableOrganizationContract(Guid organizationId, DateOnly effectiveOn, CancellationToken ct);
    Task<ImmutableArray<EligibleProgramConfiguration>> GetEligibleProgramConfigurations(Guid organizationId, Guid customerId, DateOnly effectiveOn, CancellationToken ct);
    /// <summary>Serializes a current-eligibility decision with organization, agreement, program and membership changes in an ambient local transaction.</summary>
    Task LockForCreditEligibilityAsync(Guid organizationId, CancellationToken ct);
}

public sealed record OrganizationSummary(Guid OrganizationId, string OrganizationNumber, string DisplayName);
public sealed record OrganizationOperationalStatus(Guid OrganizationId, string Status, string VerificationStatus, bool Operational);
public sealed record EmployeeMembershipStatus(Guid OrganizationId, Guid MembershipId, Guid? CustomerId, string Status,
    string LinkingStatus, DateOnly? EmploymentStartDate, DateOnly? EmploymentEndDate);
public sealed record OrganizationContractSnapshot(Guid OrganizationId, Guid ContractId, string ContractNumber, int Version,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, int MaximumEmployees, long AggregateExposureCeilingRial, long DefaultEmployeeCeilingRial,
    string GuaranteeType, string RepaymentResponsibility, string FundingResponsibility);
public sealed record EligibleProgramConfiguration(Guid OrganizationId, Guid MembershipId, Guid ProgramId, Guid OrganizationContractId,
    string ProgramCode, string ProgramName, long DefaultEmployeeCeilingRial, long MaximumEmployeeCeilingRial,
    long AggregateProgramCeilingRial, long? ConfiguredEmployeeCeilingRial, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    string? EligibilityDescription);
