using System.Collections.Immutable;

namespace RY.Risk.Contracts;

public static class DevelopmentRiskReferences
{
    public static Guid DefaultPolicyVersionId { get; } = new("8b6457ed-acb1-42b0-8d62-b65e29e5b001");
}

public interface IRiskPolicyQuery
{
    Task<bool> IsEffectiveAsync(Guid versionId, DateTimeOffset at, CancellationToken ct);
    Task<bool> IsApprovedAsync(Guid versionId, CancellationToken ct);
}

public interface IRiskAssessmentService
{
    Task<RiskAssessmentResult> AssessAsync(RiskAssessmentRequest request, CancellationToken ct);
    // Internal callers share one server-authored instant between quote revalidation and assessment.
    Task<RiskAssessmentResult> AssessAtAsync(RiskAssessmentRequest request, DateTimeOffset at, CancellationToken ct);
}

// Read-only policy preview over trusted module-provided facts. Does not grant credit or persist assessment evidence.
public interface IRiskEligibilityPreview
{
    Task<long?> GetMaximumEligibleLimitAsync(Guid policyVersionId, RiskFacts facts, DateTimeOffset at, CancellationToken ct);
}

public enum RiskRecommendation { EligibleForReview, ManualReviewRequired, AdditionalInformationRequired, Ineligible }
public enum RiskRuleOutcome { Pass, Fail, RequiresReview, InsufficientData, NotApplicable }

public sealed record RiskFacts(bool? CustomerActive, bool? KycApproved, bool? CustomerInformationComplete,
    bool? CustomerNotSuspended, bool? ProductActive, bool? ProductVersionEffective, long? MinimumCreditLimitRial,
    long? MaximumCreditLimitRial, bool OrganizationRequired = false, bool? MembershipConfirmed = null,
    bool? OrganizationActive = null, bool? AgreementEffective = null, bool? OrganizationProgramActive = null,
    long? EmployeeCeilingRial = null, long? AggregateRemainingRial = null, bool? ExposureAllowed = null,
    bool? NoIncompatibleFacility = null, bool? NoDuplicateApplication = null, bool? NoManualRestriction = null,
    bool RequiresManualApproval = false);

public sealed record RiskAssessmentRequest(Guid CustomerId, Guid CreditApplicationId, Guid ProductVersionId,
    Guid RiskPolicyVersionId, long RequestedAmountRial, RiskFacts Facts);

public sealed record RiskEvaluatedRule(string RuleCode, int RuleVersion, string ApplicableScope, int EvaluationOrder,
    RiskRuleOutcome Outcome, string ReasonCode, string EvidenceReference, DateTimeOffset EvaluatedAt);

public sealed record RiskAssessmentResult(Guid Id, Guid CustomerId, Guid CreditApplicationId, Guid ProductVersionId,
    Guid RiskPolicyVersionId, DateTimeOffset AssessedAt, RiskRecommendation Recommendation, long RecommendedLimitRial,
    long MaximumEligibleLimitRial, ImmutableArray<string> ReasonCodes, ImmutableArray<RiskEvaluatedRule> Rules,
    string AssessmentEnvironment, string? CorrelationId);

// Providers derive facts from current module-owned records. The simulation API never accepts asserted real-customer facts.
public interface IRiskSimulationFactsProvider
{
    Task<RiskFacts?> GetFactsAsync(Guid customerId, Guid productVersionId, long requestedAmountRial, CancellationToken ct);
}
