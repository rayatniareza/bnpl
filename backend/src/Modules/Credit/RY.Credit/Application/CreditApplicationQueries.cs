using System.Collections.Immutable;
using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Organizations.Contracts;
using RY.Products.Contracts;

namespace RY.Credit.Application;

internal sealed partial class CreditApplicationWorkflow
{
    public async Task<CreditApplicationView?> GetAsync(Guid applicationId, Guid customerId, CancellationToken ct = default)
    {
        var application = await store.FindAsync(applicationId, customerId, false, ct);
        return application is null ? null : View(application);
    }

    public async Task<CreditOffer> ApplicationOffer(Guid id, Guid customerId, CancellationToken ct)
    {
        var application = await Find(id, customerId, false, ct);
        var now = time.GetUtcNow();
        // A draft is not a competing application against itself.
        var current = await eligibility.Resolve(customerId, application.Selection(), application.Id, false, now, ct);
        return await eligibility.Preview(current, application.Type, now, ct);
    }

    public async Task<OperatorApplication> Inspect(Guid id, IProductCatalogQuery catalog, IOrganizationQueries organizations, CancellationToken ct)
    {
        var a = await Find(id, null, false, ct);
        var customer = await customers.GetForCustomerAsync(a.CustomerId, false, ct);
        var product = await catalog.GetVersionAsync(a.ProductVersionId, ct);
        var membership = a.OrganizationId is { } org && a.EmployeeMembershipId is { } member
            ? await organizations.GetEmployeeMembershipStatus(org, member, ct) : null;
        return Operator(a) with { Customer = customer, Membership = membership,
            Product = product is null ? null : ApplicationEligibility.Offer(product, a.Type, product.MaximumCreditLimitRial, []) };
    }

    public async Task<ApplicationPage<CreditApplicationView>> List(Guid? customerId, string? status, string? applicationType,
        Guid? organizationId, int? page, int? pageSize, bool admin, CancellationToken ct)
    {
        var actualPage = page ?? 1;
        var size = pageSize ?? 20;
        if (actualPage is < 1 or > 10000 || size is < 1 or > 100)
            throw new CreditApplicationException("credit.application_page_invalid", 400);
        var query = store.Applications;
        if (customerId is { } customer) query = query.Where(a => a.CustomerId == customer);
        if (organizationId is { } organization) query = query.Where(a => a.ScopeOrganizationId == organization);
        if (status is not null)
        {
            if (!Enum.TryParse<CreditApplicationStatus>(status, out var state) || !Enum.IsDefined(state) || state.ToString() != status)
                throw new CreditApplicationException("credit.application_status_invalid", 400);
            query = query.Where(a => a.Status == state);
        }
        if (applicationType is not null)
        {
            if (!Enum.TryParse<CreditApplicationType>(applicationType, out var type) || !Enum.IsDefined(type) || type.ToString() != applicationType)
                throw new CreditApplicationException("credit.application_type_invalid", 400);
            query = query.Where(a => a.Type == type);
        }
        var count = await store.CountAsync(query, ct);
        var found = await store.ListAsync(query.OrderByDescending(a => a.CreatedAtUtc).ThenByDescending(a => a.Id)
            .Skip((actualPage - 1) * size).Take(size), ct);
        return new(found.Select(a => admin ? Operator(a) : View(a)).ToArray(), count, actualPage, size);
    }

    private static CreditApplicationView View(CreditApplication a) => new(a.Id, a.ApplicationNumber, a.CustomerId, a.ProductId,
        a.ProductVersionId, a.Type.ToString(), a.OrganizationId, a.EmployeeMembershipId, a.OrganizationProgramId, a.OrganizationContractId,
        ApplicationEligibility.Rial(a.RequestedAmountRial), Rial(a.RecommendedAmountRial), Rial(a.MaximumEligibleAmountRial),
        Rial(a.ApprovedAmountRial), a.Status.ToString(), a.SubmittedAtUtc, a.TermsAcceptedAtUtc, a.CustomerVisibleMessage,
        a.Version, a.FacilityId, a.CreatedAtUtc, a.UpdatedAtUtc,
        a.History.OrderBy(h => h.Version).Where(h => h.Action is not ("officer_assigned" or "draft_updated"))
            .Select(h => new CreditApplicationStatusView(h.Status.ToString(), h.AtUtc, h.CustomerVisibleMessage)).ToImmutableArray())
        { RequiresMaximumEligibleAmount = a.RequiresMaximumEligibleAmount };

    private static OperatorApplication Operator(CreditApplication a) => new(View(a), a.RiskAssessmentId, a.RiskPolicyVersionId,
        a.AssignedOfficerId, a.ReviewedAtUtc, a.ApprovedBy, a.ApprovedAtUtc, a.ReasonCode, a.InternalNotes,
        a.History.OrderBy(h => h.Version).Select(h => new OperatorHistory(h.Version, h.Status.ToString(), h.Action, h.ActorId,
            h.AtUtc, h.ReasonCode, h.CustomerVisibleMessage, h.InternalNotes, h.AssignedOfficerId, h.ProductVersionId,
            h.RiskPolicyVersionId, h.RiskAssessmentId, h.OrganizationContractId, ApplicationEligibility.Rial(h.RequestedAmountRial),
            Rial(h.RecommendedAmountRial), Rial(h.MaximumEligibleAmountRial), Rial(h.ApprovedAmountRial), h.TermsAcceptedAtUtc)).ToImmutableArray());

    private static string? Rial(long? amount) => amount is { } value ? ApplicationEligibility.Rial(value) : null;
}
