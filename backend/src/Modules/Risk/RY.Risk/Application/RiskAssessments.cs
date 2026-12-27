using RY.Audit.Contracts;
using RY.Risk.Contracts;
using RY.Risk.Domain;

namespace RY.Risk.Application;

internal sealed record RiskRuntime(string EnvironmentName, bool Development)
{
    public void RequireDevelopment()
    {
        if (!Development) throw new RiskError(404, "RISK_DEVELOPMENT_ONLY");
    }
}

internal interface IRiskCorrelation
{
    string? GetCorrelationId();
}

internal sealed class RiskAssessments(IRiskStore store, RiskCatalog catalog, TimeProvider clock, RiskRuntime runtime,
    IRiskCorrelation correlation, IAuditWriter audit, IEnumerable<IRiskSimulationFactsProvider> providers) : IRiskAssessmentService
{
    public Task<RiskAssessmentResult> AssessAsync(RiskAssessmentRequest request, CancellationToken ct) =>
        AssessAtAsync(request, clock.GetUtcNow(), ct);

    public async Task<RiskAssessmentResult> AssessAtAsync(RiskAssessmentRequest request, DateTimeOffset at, CancellationToken ct)
    {
        runtime.RequireDevelopment();
        if (request.CustomerId == Guid.Empty || request.CreditApplicationId == Guid.Empty || request.ProductVersionId == Guid.Empty ||
            request.RequestedAmountRial <= 0 || request.Facts is null) throw new RiskError(400, "INVALID_RISK_ASSESSMENT");
        var entry = await catalog.FindVersionAsync(request.RiskPolicyVersionId, ct) ?? throw new RiskError(404, "RISK_POLICY_VERSION_NOT_FOUND");
        if (entry.Version.ApprovedAt is null) throw new RiskError(409, "RISK_POLICY_NOT_APPROVED");
        var result = RiskEngine.Evaluate(request, entry.Version.Rules, at, Guid.NewGuid(), runtime.EnvironmentName,
            correlation.GetCorrelationId(), RiskCatalog.Effective(entry.Policy, entry.Version, at));
        await store.AppendAsync(new(result, request.Facts, request.RequestedAmountRial), ct);
        await audit.WriteAsync("Risk", "RiskAssessmentRecorded", "RiskAssessment", result.Id, reasonCode: result.Recommendation.ToString());
        return result;
    }

    public async Task<RiskAssessmentResult> SimulateAsync(Guid policyVersionId, Guid productVersionId, Guid? customerId,
        string? scenario, long amount, CancellationToken ct)
    {
        runtime.RequireDevelopment();
        if (amount <= 0 || productVersionId == Guid.Empty || customerId == Guid.Empty || (customerId is null) == (scenario is null))
            throw new RiskError(400, "INVALID_RISK_SIMULATION");
        var entry = await catalog.FindVersionAsync(policyVersionId, ct) ?? throw new RiskError(404, "RISK_POLICY_VERSION_NOT_FOUND");
        RiskFacts facts;
        if (customerId is { } key)
        {
            var provider = providers.SingleOrDefault() ?? throw new RiskError(503, "RISK_FACTS_PROVIDER_UNAVAILABLE");
            facts = await provider.GetFactsAsync(key, productVersionId, amount, ct) ?? throw new RiskError(404, "RISK_SIMULATION_SUBJECT_NOT_FOUND");
        }
        else
        {
            facts = new(true, true, true, true, true, true, 1_000_000, 40_000_000, AggregateRemainingRial: 40_000_000,
                ExposureAllowed: true, NoIncompatibleFacility: true, NoDuplicateApplication: true, NoManualRestriction: true);
            facts = scenario switch
            {
                "Eligible" => facts,
                "MissingInformation" => facts with { KycApproved = null, AggregateRemainingRial = null },
                "Ineligible" => facts with { CustomerActive = false, CustomerNotSuspended = false },
                _ => throw new RiskError(400, "UNKNOWN_RISK_SIMULATION_SCENARIO")
            };
        }
        var input = new RiskAssessmentRequest(customerId ?? Guid.Empty, Guid.Empty, productVersionId, policyVersionId, amount, facts);
        return RiskEngine.Evaluate(input, entry.Version.Rules, clock.GetUtcNow(), Guid.Empty, runtime.EnvironmentName,
            correlation.GetCorrelationId(), policyEffective: true);
    }

    public Task<RiskAssessmentResult[]> ListAsync(Guid? applicationId, int page, int pageSize, CancellationToken ct)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 100) throw new RiskError(400, "INVALID_RISK_PAGE");
        return store.ListAssessmentsAsync(applicationId, (page - 1) * pageSize, pageSize, ct);
    }

    public async Task<RiskEvidence> GetAsync(Guid id, CancellationToken ct) => await store.GetAssessmentAsync(id, ct)
        ?? throw new RiskError(404, "RISK_ASSESSMENT_NOT_FOUND");
}
