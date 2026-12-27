using System.Collections.Immutable;
using RY.Risk.Contracts;

namespace RY.Risk.Domain;

internal sealed record RiskRule(string RuleCode, int EvaluationOrder, string MissingOutcome, long? MaximumAmountRial = null);

internal static class RiskEngine
{
    private static readonly string[] Required = ["CustomerActive", "KycApproved", "CustomerInformationComplete",
        "CustomerNotSuspended", "ProductActive", "ProductVersionEffective", "ProductLimits", "OrganizationMembership",
        "OrganizationActive", "OrganizationAgreement", "OrganizationProgram", "EmployeeCeiling", "AggregateCreditLimit",
        "ExposureAllowed", "NoIncompatibleFacility", "NoDuplicateApplication", "NoManualRestriction", "ManualApproval"];

    public static RiskRule[] Defaults() => Required.Select((code, index) => new RiskRule(code, (index + 1) * 10, "RequireInformation")).ToArray();

    public static bool Valid(RiskRule[] rules) => rules.Length == Required.Length && rules.All(r => r is not null) &&
        rules.Select(r => r.RuleCode).Order(StringComparer.Ordinal).SequenceEqual(Required.Order(StringComparer.Ordinal)) &&
        rules.Select(r => r.EvaluationOrder).Distinct().Count() == rules.Length && rules.All(r =>
            r.EvaluationOrder is >= 0 and <= 1000 && r.MissingOutcome is "RequireInformation" or "RequireReview" or "Ineligible" &&
            (r.MaximumAmountRial is null || (r.RuleCode is "ProductLimits" or "EmployeeCeiling" or "AggregateCreditLimit" && r.MaximumAmountRial > 0)));

    internal static long? MaximumEligibleLimit(Guid policyVersionId, RiskFacts facts, RiskRule[] rules, DateTimeOffset at)
    {
        // All amount rules accept a minimum and/or cap the upper bound. Evaluate at the minimum so a tighter
        // policy cap does not erroneously make the entire offer ineligible.
        if (facts.MinimumCreditLimitRial is not > 0) return null;
        var result = Evaluate(new(Guid.Empty, Guid.Empty, Guid.Empty, policyVersionId, facts.MinimumCreditLimitRial.Value, facts),
            rules, at, Guid.Empty, "", null, policyEffective: true);
        return (result.Recommendation is RiskRecommendation.EligibleForReview or RiskRecommendation.ManualReviewRequired) &&
            result.Rules.All(r => r.Outcome != RiskRuleOutcome.InsufficientData) ? result.MaximumEligibleLimitRial : null;
    }

    public static RiskAssessmentResult Evaluate(RiskAssessmentRequest input, IEnumerable<RiskRule> rules, DateTimeOffset at,
        Guid assessmentId, string environment, string? correlationId, bool policyEffective)
    {
        var f = input.Facts;
        var amount = input.RequestedAmountRial;
        var decision = RiskRecommendation.EligibleForReview;
        var evaluated = ImmutableArray.CreateBuilder<RiskEvaluatedRule>();
        var maximum = long.MaxValue;
        if (!policyEffective)
            Add("PolicyEffective", 0, "All", RiskRuleOutcome.Fail, "RISK_POLICY_NOT_EFFECTIVE", RiskRecommendation.Ineligible);

        foreach (var r in rules.OrderBy(r => r.EvaluationOrder).ThenBy(r => r.RuleCode, StringComparer.Ordinal))
        {
            var corporate = r.RuleCode is "OrganizationMembership" or "OrganizationActive" or "OrganizationAgreement" or "OrganizationProgram" or "EmployeeCeiling";
            var scope = corporate ? "Corporate" : "All";
            if (corporate && !f.OrganizationRequired)
            {
                Add(r.RuleCode, r.EvaluationOrder, scope, RiskRuleOutcome.NotApplicable, "NOT_APPLICABLE", RiskRecommendation.EligibleForReview);
                continue;
            }
            long? Ceiling(long? value)
            {
                if (value is not { } available || available < 0) { maximum = 0; return null; }
                available = Math.Min(available, r.MaximumAmountRial ?? long.MaxValue);
                maximum = Math.Min(maximum, available);
                return available;
            }
            bool? pass = r.RuleCode switch
            {
                "CustomerActive" => f.CustomerActive,
                "KycApproved" => f.KycApproved,
                "CustomerInformationComplete" => f.CustomerInformationComplete,
                "CustomerNotSuspended" => f.CustomerNotSuspended,
                "ProductActive" => f.ProductActive,
                "ProductVersionEffective" => f.ProductVersionEffective,
                "ProductLimits" => Ceiling(f.MaximumCreditLimitRial) is { } max && f.MinimumCreditLimitRial is > 0
                    ? amount >= f.MinimumCreditLimitRial && amount <= max : null,
                "OrganizationMembership" => f.MembershipConfirmed,
                "OrganizationActive" => f.OrganizationActive,
                "OrganizationAgreement" => f.AgreementEffective,
                "OrganizationProgram" => f.OrganizationProgramActive,
                "EmployeeCeiling" => Ceiling(f.EmployeeCeilingRial) is { } employee ? amount <= employee : null,
                "AggregateCreditLimit" => Ceiling(f.AggregateRemainingRial) is { } aggregate ? amount <= aggregate : null,
                "ExposureAllowed" => f.ExposureAllowed,
                "NoIncompatibleFacility" => f.NoIncompatibleFacility,
                "NoDuplicateApplication" => f.NoDuplicateApplication,
                "NoManualRestriction" => f.NoManualRestriction,
                "ManualApproval" => !f.RequiresManualApproval,
                _ => null
            };
            var next = pass switch
            {
                true => RiskRecommendation.EligibleForReview,
                false when r.RuleCode == "ManualApproval" => RiskRecommendation.ManualReviewRequired,
                false => RiskRecommendation.Ineligible,
                _ => r.MissingOutcome switch { "Ineligible" => RiskRecommendation.Ineligible,
                    "RequireReview" => RiskRecommendation.ManualReviewRequired, _ => RiskRecommendation.AdditionalInformationRequired }
            };
            var outcome = pass == true ? RiskRuleOutcome.Pass : pass is null ? RiskRuleOutcome.InsufficientData :
                next == RiskRecommendation.ManualReviewRequired ? RiskRuleOutcome.RequiresReview : RiskRuleOutcome.Fail;
            Add(r.RuleCode, r.EvaluationOrder, scope, outcome, $"{r.RuleCode}:{outcome}", next);
        }

        var entries = evaluated.ToImmutable();
        if (maximum == long.MaxValue && f.MaximumCreditLimitRial != long.MaxValue) maximum = 0;
        var recommended = decision is RiskRecommendation.EligibleForReview or RiskRecommendation.ManualReviewRequired
            && entries.All(r => r.Outcome != RiskRuleOutcome.InsufficientData) ? Math.Min(amount, maximum) : 0;
        return new(assessmentId, input.CustomerId, input.CreditApplicationId, input.ProductVersionId, input.RiskPolicyVersionId,
            at, decision, recommended, maximum, entries.Where(v => v.Outcome is not (RiskRuleOutcome.Pass or RiskRuleOutcome.NotApplicable))
                .Select(v => v.ReasonCode).ToImmutableArray(), entries, environment, correlationId);

        void Add(string rule, int order, string scope, RiskRuleOutcome outcome, string reason, RiskRecommendation next)
        {
            decision = (RiskRecommendation)Math.Max((int)decision, (int)next);
            evaluated.Add(new(rule, 1, scope, order, outcome, reason, $"snapshot:{rule}", at));
        }
    }
}
