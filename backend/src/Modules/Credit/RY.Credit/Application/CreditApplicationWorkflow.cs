using System.Globalization;
using RY.Audit.Contracts;
using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Customers.Contracts;
using RY.Risk.Contracts;

namespace RY.Credit.Application;

internal sealed partial class CreditApplicationWorkflow(IApplicationStore store, ICustomerCreditLookup customers,
    ApplicationEligibility eligibility, IRiskAssessmentService risk, ICreditActivation activation, IAuditWriter audit,
    TimeProvider time, CreditApplicationMode mode) : ICreditApplicationService
{
    public Task<CreditOffer[]> Offers(Guid customerId, CancellationToken ct) => eligibility.Offers(customerId, ct);

    public async Task<Guid> ResolveCustomer(Guid identityId, CancellationToken ct) =>
        (await customers.GetForIdentityAsync(identityId, ct))?.CustomerId ?? throw Missing();

    public async Task<CreditApplicationView> SaveDraft(Guid? id, Guid customerId, Guid actor, ApplicationInput input, CancellationToken ct)
    {
        RequireDevelopment();
        var terms = Selection(input);
        var application = id is { } existing ? await Find(existing, customerId, true, ct) : null;
        application?.Expect(input.Version ?? 0, CreditApplicationStatus.Draft);
        var now = time.GetUtcNow();
        var current = await eligibility.Resolve(customerId, terms, id ?? Guid.Empty, true, now, ct);
        RequireCurrent(current, terms.AmountRial);
        if (application?.RequiresMaximumEligibleAmount == true || input.RequireMaximumEligibleAmount)
            await RequireQuotedAmount(current, terms.AmountRial, exactMaximum: true, now, ct);
        if (application is null)
        {
            application = new(await store.NextNumberAsync(ct), customerId, terms, actor, now, input.RequireMaximumEligibleAmount);
            store.Add(application);
        }
        else application.Edit(input.Version!.Value, terms, actor, now);
        await Persist(application, id is null ? "CreditApplicationDraftCreated" : "CreditApplicationDraftUpdated", actor, ct);
        return View(application);
    }

    public async Task<CreditApplicationView> Submit(Guid id, Guid customerId, Guid actor, ApplicationSubmission input, CancellationToken ct)
    {
        RequireDevelopment();
        if (!input.AcceptTerms) throw new CreditApplicationException("credit.terms_acceptance_required", 400);
        var a = await Find(id, customerId, true, ct);
        a.Expect(input.Version, CreditApplicationStatus.Draft, CreditApplicationStatus.InformationRequested);
        var now = time.GetUtcNow();
        var current = await eligibility.Resolve(customerId, a.Selection(), a.Id, true, now, ct);
        if (a.Type == CreditApplicationType.Corporate && current.Program is null)
            throw new CreditApplicationException("credit.organization_not_eligible", 422);
        if (a.RequiresMaximumEligibleAmount || input.RequireCurrentEligibility)
        {
            RequireCurrent(current, a.RequestedAmountRial);
            await RequireQuotedAmount(current, a.RequestedAmountRial,
                a.RequiresMaximumEligibleAmount && a.Status == CreditApplicationStatus.Draft, now, ct);
        }
        a.Submit(input.Version, current.Agreement?.ContractId, current.Terms.RiskPolicyVersionId, actor, now);
        var request = AssessmentRequest(a, current, a.RequestedAmountRial);
        var assessment = a.RequiresMaximumEligibleAmount || input.RequireCurrentEligibility
            ? await risk.AssessAtAsync(request, now, ct)
            : await risk.AssessAsync(request, ct);
        var outcome = assessment.Recommendation switch
        {
            RiskRecommendation.EligibleForReview or RiskRecommendation.ManualReviewRequired => CreditApplicationStatus.PendingReview,
            RiskRecommendation.AdditionalInformationRequired => CreditApplicationStatus.InformationRequested,
            _ => CreditApplicationStatus.Rejected
        };
        var reason = outcome == CreditApplicationStatus.PendingReview ? null : assessment.ReasonCodes.FirstOrDefault();
        a.Assess(assessment.Id, assessment.RecommendedLimitRial, assessment.MaximumEligibleLimitRial, outcome, reason, actor, now);
        await Persist(a, "CreditApplicationSubmitted", actor, ct);
        if (outcome != CreditApplicationStatus.PendingReview)
            await audit.WriteAsync("Credit", "CreditApplicationAssessed", "CreditApplication", a.Id,
                reasonCode: outcome.ToString(), actorId: actor);
        return View(a);
    }

    public async Task<CreditApplicationView> Withdraw(Guid id, Guid customerId, Guid actor, long version, CancellationToken ct)
    {
        RequireDevelopment();
        var a = await Find(id, customerId, true, ct);
        a.Withdraw(version, actor, time.GetUtcNow());
        await Persist(a, "CreditApplicationWithdrawn", actor, ct);
        return View(a);
    }

    public async Task<OperatorApplication> Assign(Guid id, Guid actor, ApplicationAssignment input, CancellationToken ct)
    {
        RequireDevelopment();
        // The authorized officer claims the application; customer or arbitrary staff ids are not valid assignments.
        if (input.OfficerId is { } officer && officer != actor) throw new CreditApplicationException("credit.application_self_assignment_only", 403);
        var a = await Find(id, null, true, ct);
        a.Assign(input.Version, actor, actor, time.GetUtcNow());
        await Persist(a, "CreditApplicationAssigned", actor, ct);
        return Operator(a);
    }

    public async Task<OperatorApplication> Decide(Guid id, Guid actor, ApplicationDecision input, bool reject, CancellationToken ct)
    {
        RequireDevelopment();
        var reason = (input.ReasonCode ?? "").Trim();
        if (reason.Length is 0 or > 80 || !char.IsAsciiLetter(reason[0]) ||
            reason.Any(c => !char.IsAsciiLetter(c) && c is not ('_' or '-' or '.')))
            throw new CreditApplicationException("credit.application_reason_required", 400);
        var note = Text(input.InternalNotes, 2000);
        var message = Text(input.CustomerVisibleMessage, 1000);
        if (!reject && message is null) throw new CreditApplicationException("credit.application_message_required", 400);
        var a = await Find(id, null, true, ct);
        var now = time.GetUtcNow();
        if (reject) a.Reject(input.Version, reason, message, note, actor, now);
        else a.RequestInformation(input.Version, reason, message, note, actor, now);
        await Persist(a, reject ? "CreditApplicationRejected" : "CreditApplicationInformationRequested", actor, ct, reason);
        return Operator(a);
    }

    public async Task<OperatorApplication> Approve(Guid id, Guid actor, ApplicationApproval input, CancellationToken ct)
    {
        RequireDevelopment();
        var amount = ParseAmount(input.ApprovedAmountRial);
        var note = Text(input.InternalNotes, 2000);
        var a = await Find(id, null, true, ct);
        a.Expect(input.Version, CreditApplicationStatus.PendingReview);
        if (a.AssignedOfficerId is null) throw new CreditApplicationException("credit.application_assignment_required");
        if (amount > a.RequestedAmountRial || a.MaximumEligibleAmountRial is not { } prior || amount > prior)
            throw new CreditApplicationException("credit.approved_amount_out_of_bounds", 422);
        var now = time.GetUtcNow();
        var current = await eligibility.Resolve(a.CustomerId, a.Selection(), a.Id, true, now, ct);
        RequireDecisionContext(a, current, amount);
        var fresh = await risk.AssessAsync(AssessmentRequest(a, current, amount), ct);
        RequireApproval(fresh, amount);
        await activation.CheckAllocationAsync(Activation(a, actor, current, amount, now), ct);
        a.Approve(input.Version, amount, fresh.MaximumEligibleLimitRial, fresh.Id, note, actor, now);
        await Persist(a, "CreditApplicationApproved", actor, ct);
        return Operator(a);
    }

    public async Task<OperatorApplication> Activate(Guid id, Guid actor, long version, CancellationToken ct)
    {
        RequireDevelopment();
        var a = await Find(id, null, true, ct);
        // Explicit activation is retry-safe after the ambient commit, including a lost HTTP acknowledgment.
        if (a.Status == CreditApplicationStatus.Activated && (version == a.Version - 1 || version == a.Version)) return Operator(a);
        a.Expect(version, CreditApplicationStatus.Approved);
        var amount = a.ApprovedAmountRial!.Value;
        var now = time.GetUtcNow();
        var current = await eligibility.Resolve(a.CustomerId, a.Selection(), a.Id, true, now, ct);
        RequireDecisionContext(a, current, amount);
        var facility = await activation.ActivateAsync(Activation(a, actor, current, amount, now), ct);
        a.Activate(version, facility.Id, actor, now);
        await Persist(a, "CreditApplicationActivated", actor, ct);
        return Operator(a);
    }

    private static RiskAssessmentRequest AssessmentRequest(CreditApplication a, ApplicationEligibility.Current current, long amount) =>
        new(a.CustomerId, a.Id, a.ProductVersionId, current.Terms.RiskPolicyVersionId, amount, current.Facts);

    private static void RequireApproval(RiskAssessmentResult result, long amount)
    {
        if (result.Recommendation is not (RiskRecommendation.EligibleForReview or RiskRecommendation.ManualReviewRequired) ||
            result.Rules.Any(r => r.Outcome == RiskRuleOutcome.InsufficientData) || result.MaximumEligibleLimitRial < amount)
            throw new CreditApplicationException("credit.current_risk_ineligible", 422);
    }

    private static void RequireDecisionContext(CreditApplication a, ApplicationEligibility.Current current, long amount)
    {
        RequireCurrent(current, amount);
        if (a.RiskPolicyVersionId != current.Terms.RiskPolicyVersionId || a.OrganizationContractId != current.Agreement?.ContractId)
            throw new CreditApplicationException("credit.application_context_changed", 409);
    }

    private static void RequireCurrent(ApplicationEligibility.Current current, long amount)
    {
        if (!current.Reasons.IsEmpty)
            throw new CreditApplicationException(current.Reasons[0], current.Reasons[0] == "DUPLICATE_APPLICATION" ? 409 : 422);
        if (amount < current.Terms.MinimumCreditLimitRial || amount > current.Maximum)
            throw new CreditApplicationException("credit.application_amount_out_of_bounds", 422);
    }

    private async Task RequireQuotedAmount(ApplicationEligibility.Current current, long amount, bool exactMaximum,
        DateTimeOffset now, CancellationToken ct)
    {
        if (await eligibility.MaximumEligible(current, now, ct) is not { } maximum)
            throw new CreditApplicationException("credit.current_risk_ineligible", 422);
        if (amount > maximum || (exactMaximum && amount != maximum))
            throw new CreditApplicationException("credit.application_quote_changed", 409);
    }

    private static ActivateFacility Activation(CreditApplication a, Guid actor, ApplicationEligibility.Current current, long amount,
        DateTimeOffset now) => new(a.Id, a.CustomerId, a.ProductVersionId, amount, current.Terms.IsRevolving,
        now.AddDays(current.Terms.CreditValidityDays), actor, a.OrganizationId, a.EmployeeMembershipId, a.OrganizationProgramId, a.OrganizationContractId);

    private async Task Persist(CreditApplication a, string action, Guid actor, CancellationToken ct, string? reason = null)
    {
        await store.SaveAsync(ct);
        await audit.WriteAsync("Credit", action, "CreditApplication", a.Id, reasonCode: reason, actorId: actor);
    }

    private void RequireDevelopment()
    {
        if (!mode.Enabled) throw new CreditApplicationException("credit.development_only", 503);
    }

    private async Task<CreditApplication> Find(Guid id, Guid? customerId, bool locked, CancellationToken ct) =>
        await store.FindAsync(id, customerId, locked, ct) ?? throw Missing();

    private static CreditApplicationException Missing() => new("credit.application_not_found", 404);

    private static ApplicationSelection Selection(ApplicationInput input)
    {
        var type = input.ApplicationType switch
        {
            "Individual" => CreditApplicationType.Individual, "Corporate" => CreditApplicationType.Corporate,
            _ => throw new CreditApplicationException("credit.application_type_invalid", 400)
        };
        return new(input.ProductId, input.ProductVersionId, type, input.OrganizationId, input.EmployeeMembershipId,
            input.OrganizationProgramId, ParseAmount(input.RequestedAmountRial));
    }

    private static long ParseAmount(string? value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0
        ? amount : throw new CreditApplicationException("credit.application_amount_invalid", 400);

    private static string? Text(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.Length > max || text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            throw new CreditApplicationException("credit.application_review_text_invalid", 400);
        return text;
    }
}

internal sealed record CreditApplicationMode(bool Enabled);
