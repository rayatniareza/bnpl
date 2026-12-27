using System.Collections.Immutable;
using RY.Credit.Contracts;
using RY.Customers.Contracts;
using RY.Organizations.Contracts;

namespace RY.Credit.Application;

internal sealed record ApplicationInput(Guid ProductId, Guid ProductVersionId, string ApplicationType,
    Guid? OrganizationId, Guid? EmployeeMembershipId, Guid? OrganizationProgramId, string RequestedAmountRial, long? Version,
    bool RequireMaximumEligibleAmount = false);
internal sealed record ApplicationVersion(long Version);
internal sealed record ApplicationSubmission(long Version, bool AcceptTerms, bool RequireCurrentEligibility = false);
internal sealed record ApplicationAssignment(long Version, Guid? OfficerId);
internal sealed record ApplicationDecision(long Version, string? ReasonCode, string? CustomerVisibleMessage, string? InternalNotes);
internal sealed record ApplicationApproval(long Version, string ApprovedAmountRial, string? InternalNotes);
internal sealed record ApplicationPage<T>(T[] Items, int Total, int Page, int PageSize);

internal sealed record CreditOffer(Guid ProductId, Guid ProductVersionId, string Code, string DisplayName,
    string ProductType, string ApplicationType, Guid? OrganizationId, string? OrganizationName, Guid? EmployeeMembershipId,
    Guid? OrganizationProgramId, string? ProgramName, string MinimumCreditLimitRial, string MaximumCreditLimitRial,
    int CreditValidityDays, bool IsRevolving, int InstallmentCount, int InitialPaymentBasisPoints,
    string RepaymentFrequency, string FirstPaymentTiming, int GracePeriodDays, bool Eligible,
    ImmutableArray<string> ReasonCodes, string Currency = "IRR", bool DevelopmentOnly = true,
    string? MaximumEligibleAmountRial = null);

internal sealed record OperatorHistory(long Version, string Status, string Action, Guid ActorId, DateTimeOffset AtUtc,
    string? ReasonCode, string? CustomerVisibleMessage, string? InternalNotes, Guid? AssignedOfficerId, Guid ProductVersionId,
    Guid? RiskPolicyVersionId, Guid? RiskAssessmentId, Guid? OrganizationContractId, string RequestedAmountRial,
    string? RecommendedAmountRial, string? MaximumEligibleAmountRial, string? ApprovedAmountRial, DateTimeOffset? TermsAcceptedAtUtc);

internal sealed record OperatorApplication : CreditApplicationView
{
    public OperatorApplication(CreditApplicationView view, Guid? riskAssessmentId, Guid? riskPolicyVersionId,
        Guid? assignedOfficerId, DateTimeOffset? reviewedAtUtc, Guid? approvedBy, DateTimeOffset? approvedAtUtc,
        string? reasonCode, string? internalNotes, ImmutableArray<OperatorHistory> reviewHistory) : base(view)
    {
        RiskAssessmentId = riskAssessmentId;
        RiskPolicyVersionId = riskPolicyVersionId;
        AssignedOfficerId = assignedOfficerId;
        ReviewedAtUtc = reviewedAtUtc;
        ApprovedBy = approvedBy;
        ApprovedAtUtc = approvedAtUtc;
        ReasonCode = reasonCode;
        InternalNotes = internalNotes;
        ReviewHistory = reviewHistory;
    }

    public Guid? RiskAssessmentId { get; }
    public Guid? RiskPolicyVersionId { get; }
    public Guid? AssignedOfficerId { get; }
    public DateTimeOffset? ReviewedAtUtc { get; }
    public Guid? ApprovedBy { get; }
    public DateTimeOffset? ApprovedAtUtc { get; }
    public string? ReasonCode { get; }
    public string? InternalNotes { get; }
    public ImmutableArray<OperatorHistory> ReviewHistory { get; }
    public CustomerCreditProfile? Customer { get; init; }
    public CreditOffer? Product { get; init; }
    public EmployeeMembershipStatus? Membership { get; init; }
}
