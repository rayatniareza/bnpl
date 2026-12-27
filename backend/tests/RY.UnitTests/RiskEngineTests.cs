using RY.Risk.Contracts;
using RY.Risk.Domain;

namespace RY.UnitTests;

public sealed class RiskEngineTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
    internal static RiskFacts Eligible => new(true, true, true, true, true, true, 1, long.MaxValue,
        AggregateRemainingRial: long.MaxValue, ExposureAllowed: true, NoIncompatibleFacility: true,
        NoDuplicateApplication: true, NoManualRestriction: true);

    [Fact]
    public void Same_facts_and_policy_produce_identical_order_and_exact_long_limits()
    {
        var first = Evaluate(Eligible, long.MaxValue, RiskEngine.Defaults());
        var second = Evaluate(Eligible, long.MaxValue, RiskEngine.Defaults().Reverse());
        Assert.Equal(RiskRecommendation.EligibleForReview, first.Recommendation);
        Assert.Equal(long.MaxValue, first.RecommendedLimitRial);
        Assert.Equal(first.Rules.ToArray(), second.Rules.ToArray());
        Assert.All(first.Rules, r => Assert.Equal(At, r.EvaluatedAt));
    }

    [Fact]
    public void Mandatory_failure_cannot_be_overridden_by_manual_review_or_missing_information()
    {
        var result = Evaluate(Eligible with { CustomerActive = false, KycApproved = null, RequiresManualApproval = true });
        Assert.Equal(RiskRecommendation.Ineligible, result.Recommendation);
        Assert.Equal(0, result.RecommendedLimitRial);
        Assert.Contains(result.Rules, r => r.RuleCode == "KycApproved" && r.Outcome == RiskRuleOutcome.InsufficientData);
        Assert.Contains(result.Rules, r => r.Outcome == RiskRuleOutcome.RequiresReview);
    }

    [Theory]
    [InlineData("RequireInformation", RiskRecommendation.AdditionalInformationRequired)]
    [InlineData("RequireReview", RiskRecommendation.ManualReviewRequired)]
    [InlineData("Ineligible", RiskRecommendation.Ineligible)]
    public void Unavailable_critical_facts_follow_policy_but_never_recommend_limit(string missing, RiskRecommendation expected)
    {
        var rules = RiskEngine.Defaults().Select(r => r.RuleCode == "KycApproved" ? r with { MissingOutcome = missing } : r).ToArray();
        Assert.True(RiskEngine.Valid(rules));
        var result = Evaluate(Eligible with { KycApproved = null }, rules: rules);
        Assert.Equal(expected, result.Recommendation);
        Assert.Equal(0, result.RecommendedLimitRial);
    }

    [Fact]
    public void Corporate_constraints_are_strict_and_configuration_cannot_remove_mandatory_rules()
    {
        var rules = RiskEngine.Defaults();
        Assert.False(RiskEngine.Valid(rules[..^1]));
        Assert.False(RiskEngine.Valid(rules.Select(r => r with { EvaluationOrder = 0 }).ToArray()));
        var corporate = Eligible with { OrganizationRequired = true, MembershipConfirmed = true, OrganizationActive = true,
            AgreementEffective = true, OrganizationProgramActive = true, EmployeeCeilingRial = 50, AggregateRemainingRial = 60 };
        Assert.Equal(50, Evaluate(corporate, 50).RecommendedLimitRial);
        Assert.Equal(RiskRecommendation.Ineligible, Evaluate(corporate, 51).Recommendation);
        Assert.Equal(RiskRecommendation.AdditionalInformationRequired, Evaluate(corporate with { EmployeeCeilingRial = null }).Recommendation);
    }

    [Fact]
    public void Preliminary_maximum_uses_exact_policy_limits_without_implying_approval()
    {
        const long cap = 9_007_199_254_740_995;
        var rules = RiskEngine.Defaults().Select(r => r.RuleCode == "AggregateCreditLimit" ? r with { MaximumAmountRial = cap } : r).ToArray();
        var manual = Eligible with { RequiresManualApproval = true };
        Assert.Equal(cap, RiskEngine.MaximumEligibleLimit(Guid.Empty, manual, rules, At));
        Assert.Equal(RiskRecommendation.ManualReviewRequired, Evaluate(manual, cap, rules).Recommendation);
        Assert.Equal(RiskRecommendation.Ineligible, Evaluate(manual, cap + 1, rules).Recommendation);
        Assert.Null(RiskEngine.MaximumEligibleLimit(Guid.Empty, Eligible with { MinimumCreditLimitRial = cap + 1 }, rules, At));
        Assert.Null(RiskEngine.MaximumEligibleLimit(Guid.Empty, Eligible with { KycApproved = null }, rules, At));
        Assert.Null(RiskEngine.MaximumEligibleLimit(Guid.Empty, Eligible with { KycApproved = false }, rules, At));
    }

    private static RiskAssessmentResult Evaluate(RiskFacts facts, long amount = 1, IEnumerable<RiskRule>? rules = null) =>
        RiskEngine.Evaluate(new(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, amount, facts), rules ?? RiskEngine.Defaults(),
            At, Guid.Empty, "Development", null, policyEffective: true);
}
