namespace RY.Organizations.Application;

internal sealed record OrganizationInput(string? LegalName, string? DisplayName, string? NationalIdentifier,
    string? RegistrationNumber = null, string? EconomicCode = null, string? OrganizationType = null,
    string? Industry = null, string? RepresentativeName = null, string? RepresentativeMobile = null,
    string? ContactPhone = null, string? Email = null, string? Province = null, string? City = null,
    string? Address = null, string? PostalCode = null, Guid? MerchantId = null, int? Version = null);

internal sealed record OrganizationView(Guid Id, string OrganizationNumber, string LegalName, string DisplayName,
    string NationalIdentifier, string? RegistrationNumber, string? EconomicCode, string? OrganizationType,
    string? Industry, string? RepresentativeName, string? RepresentativeMobile, string? ContactPhone, string? Email,
    string? Province, string? City, string? Address, string? PostalCode, Guid? MerchantId, string Status,
    string VerificationStatus, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, int Version);

internal sealed record ContractInput(DateOnly EffectiveFrom, DateOnly? EffectiveTo, int MaximumEmployees,
    string? AggregateExposureCeilingRial, string? DefaultEmployeeCeilingRial, string? GuaranteeType,
    string? RepaymentResponsibility, string? FundingResponsibility, Guid? ContractDocumentId = null, int? Version = null);

internal sealed record ContractView(Guid Id, Guid OrganizationId, string ContractNumber, int Version, int ConcurrencyVersion,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string Status, int MaximumEmployees, string AggregateExposureCeilingRial,
    string DefaultEmployeeCeilingRial, string GuaranteeType, string RepaymentResponsibility, string FundingResponsibility,
    Guid? ContractDocumentId, Guid? ApprovedBy, DateTimeOffset? ApprovedAtUtc);

internal sealed record ProgramInput(Guid OrganizationContractId, string? ProgramCode, string? ProgramName,
    string? Description, string? DefaultEmployeeCeilingRial, string? MaximumEmployeeCeilingRial,
    string? AggregateProgramCeilingRial, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    string? EligibilityDescription = null, int? Version = null);

internal sealed record ProgramView(Guid Id, Guid OrganizationId, Guid OrganizationContractId, string ProgramCode,
    string ProgramName, string? Description, string DefaultEmployeeCeilingRial, string MaximumEmployeeCeilingRial,
    string AggregateProgramCeilingRial, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? EligibilityDescription,
    string Status, int Version);

internal sealed record EmployeeInput(string? EmployeeNumber, string? FirstName, string? LastName, string? Mobile,
    string? NationalId, string? Department, string? Position, DateOnly? EmploymentStartDate,
    DateOnly? EmploymentEndDate, Guid? ProgramId, string? ConfiguredCeilingRial, int? Version = null);

internal sealed record EmployeeView(Guid Id, Guid OrganizationId, Guid? CustomerId, string EmployeeNumber,
    string FirstName, string LastName, string Mobile, string? NationalIdReference, string? Department, string? Position,
    DateOnly? EmploymentStartDate, DateOnly? EmploymentEndDate, Guid? ProgramId, string? ConfiguredCeilingRial,
    string MembershipStatus, string LinkingStatus, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, int Version);

internal sealed record MembershipView(Guid Id, Guid OrganizationId, string OrganizationName, string OrganizationNumber,
    string EmployeeNumber, string MembershipStatus, string LinkingStatus, string? ProgramName,
    DateOnly? EmploymentStartDate, DateOnly? EmploymentEndDate, int Version);

internal sealed record OrganizationMetrics(int TotalOrganizations, int ActiveOrganizations, int TotalEmployees,
    int PendingMembershipReviews);
internal sealed record OrganizationPage<T>(T[] Items, int Total, int Page, int PageSize);
internal sealed record OrganizationHistory(Guid Id, Guid OrganizationId, Guid? EmployeeId, Guid TargetId, Guid ActorId, string Action,
    DateTimeOffset OccurredAtUtc, string? ReasonCode);
internal sealed record VersionInput(int? Version, string? Reason = null);
internal sealed record OrganizationFilter(string? Search, string? Status, string? Sort, string? Direction,
    int? Page, int? PageSize);
