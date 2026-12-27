using System.Collections.Immutable;
using System.Globalization;
using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Customers.Contracts;
using RY.Organizations.Contracts;
using RY.Products.Contracts;
using RY.Risk.Contracts;

namespace RY.Credit.Application;

internal sealed class ApplicationEligibility(ICustomerCreditLookup customers, IOrganizationQueries organizations,
    IProductCatalogQuery catalog, IProductEligibilityService products, IRiskPolicyQuery policies, IRiskEligibilityPreview riskPreview, ICreditExposureQuery exposure,
    ICreditFacilityQuery facilities, IApplicationStore store, TimeProvider time) : IRiskSimulationFactsProvider
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Tehran).DateTime);

    internal sealed record Current(ProductTerms Terms, CustomerCreditProfile Customer, OrganizationContractSnapshot? Agreement,
        EligibleProgramConfiguration? Program, long Maximum, ImmutableArray<string> Reasons, RiskFacts Facts);

    public async Task<CreditOffer[]> Offers(Guid customerId, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var customer = await customers.GetForCustomerAsync(customerId, false, ct) ?? throw Missing();
        var terms = await catalog.ListEffectiveAsync(now, ct);
        var offers = new List<CreditOffer>();
        foreach (var term in terms.Where(p => p.Segment is "Individual" or "Both"))
        {
            var current = await Evaluate(customer, term, CreditApplicationType.Individual, null, null, Guid.Empty, now, ct);
            offers.Add(await Preview(current, CreditApplicationType.Individual, now, ct));
        }
        foreach (var orgId in (await organizations.GetCustomerMemberships(customerId, ct)).Select(x => x.OrganizationId).Distinct())
        {
            var config = await organizations.GetEligibleProgramConfigurations(orgId, customerId, Today(now), ct);
            if (config.IsEmpty) continue;
            var org = await organizations.GetOrganizationSummary(orgId, ct);
            var agreement = await organizations.GetApplicableOrganizationContract(orgId, Today(now), ct);
            foreach (var program in config)
            foreach (var term in terms.Where(p => p.Segment is "Corporate" or "Both"))
            {
                var current = await Evaluate(customer, term, CreditApplicationType.Corporate, agreement, program, Guid.Empty, now, ct);
                offers.Add(await Preview(current, CreditApplicationType.Corporate, now, ct, org?.DisplayName));
            }
        }
        return offers.ToArray();
    }

    public async Task<Current> Resolve(Guid customerId, ApplicationSelection selection, Guid applicationId, bool locked,
        DateTimeOffset now, CancellationToken ct)
    {
        if (locked && selection.OrganizationId is { } org) await organizations.LockForCreditEligibilityAsync(org, ct);
        var customer = await customers.GetForCustomerAsync(customerId, locked, ct) ?? throw Missing();
        var terms = await catalog.GetVersionAsync(selection.ProductVersionId, ct);
        if (terms is null || terms.ProductId != selection.ProductId) throw Missing();
        OrganizationContractSnapshot? agreement = null;
        EligibleProgramConfiguration? program = null;
        if (selection.OrganizationId is { } organization)
        {
            agreement = await organizations.GetApplicableOrganizationContract(organization, Today(now), ct);
            program = (await organizations.GetEligibleProgramConfigurations(organization, customerId, Today(now), ct))
                .SingleOrDefault(p => p.MembershipId == selection.MembershipId && p.ProgramId == selection.ProgramId &&
                    p.OrganizationContractId == agreement?.ContractId);
        }
        return await Evaluate(customer, terms, selection.Type, agreement, program, applicationId, now, ct);
    }

    private async Task<Current> Evaluate(CustomerCreditProfile customer, ProductTerms terms, CreditApplicationType type,
        OrganizationContractSnapshot? agreement, EligibleProgramConfiguration? program, Guid applicationId, DateTimeOffset now,
        CancellationToken ct)
    {
        var isCorporate = type == CreditApplicationType.Corporate;
        var eligibility = products.Evaluate(terms, new(type.ToString(), now, customer.HasApprovedVerification,
            program is not null, program?.ProgramId));
        var reasons = eligibility.ReasonCodes.ToBuilder();
        if (customer.Status != "Active") reasons.Add("CUSTOMER_NOT_ACTIVE");
        if (!customer.HasApprovedVerification && !reasons.Contains("VERIFIED_KYC_REQUIRED")) reasons.Add("VERIFIED_KYC_REQUIRED");
        var policyEffective = await policies.IsEffectiveAsync(terms.RiskPolicyVersionId, now, ct);
        if (!policyEffective) reasons.Add("RISK_POLICY_NOT_EFFECTIVE");
        var inScope = await facilities.ListAsync(customer.CustomerId, ct);
        var incompatible = false;
        foreach (var existing in inScope.Where(x => x.SourceApplicationId != applicationId && x.OrganizationId == program?.OrganizationId &&
            x.Status is not ("Closed" or "Expired") && (x.ExpiresAtUtc is null || now < x.ExpiresAtUtc)))
        {
            var existingProduct = existing.ProductVersionId == terms.VersionId ? terms : await catalog.GetVersionAsync(existing.ProductVersionId, ct);
            if (existingProduct?.ProductId != terms.ProductId) continue;
            incompatible = true;
            break;
        }
        if (incompatible) reasons.Add("INCOMPATIBLE_FACILITY_EXISTS");
        var duplicate = await store.CountAsync(store.Applications.Where(x => x.CustomerId == customer.CustomerId &&
            x.ProductId == terms.ProductId && x.ScopeOrganizationId == (program == null ? Guid.Empty : program.OrganizationId) &&
            x.Id != applicationId && (x.Status == CreditApplicationStatus.Draft || x.Status == CreditApplicationStatus.Submitted ||
                x.Status == CreditApplicationStatus.Assessing || x.Status == CreditApplicationStatus.PendingReview ||
                x.Status == CreditApplicationStatus.InformationRequested || x.Status == CreditApplicationStatus.Approved)), ct) > 0;
        if (duplicate) reasons.Add("DUPLICATE_APPLICATION");
        long? employee = null;
        var aggregate = terms.MaximumCreditLimitRial;
        var customerExposure = await exposure.GetExposureAsync("customer", customer.CustomerId, ct);
        aggregate = Remaining(aggregate, customerExposure);
        if (isCorporate)
        {
            if (agreement is null || program is null) { aggregate = 0; reasons.Add("ORGANIZATION_NOT_ELIGIBLE"); }
            else
            {
                var employeeCap = Math.Min(program.MaximumEmployeeCeilingRial, program.ConfiguredEmployeeCeilingRial ??
                    Math.Min(program.DefaultEmployeeCeilingRial, agreement.DefaultEmployeeCeilingRial));
                var employeeAllocated = inScope.Where(x => x.EmployeeMembershipId == program.MembershipId &&
                    x.Status is not ("Closed" or "Expired") && (x.ExpiresAtUtc is null || now < x.ExpiresAtUtc))
                    .Sum(x => ReadRial(x.CreditLimitRial));
                employee = (long)Math.Clamp(employeeCap - employeeAllocated, 0, employeeCap);
                aggregate = Math.Min(aggregate, await Remaining("organization", program.OrganizationId, agreement.AggregateExposureCeilingRial, ct));
                aggregate = Math.Min(aggregate, await Remaining("agreement", agreement.ContractId, agreement.AggregateExposureCeilingRial, ct));
                aggregate = Math.Min(aggregate, await Remaining("program", program.ProgramId, program.AggregateProgramCeilingRial, ct));
            }
        }
        var maximum = Math.Min(aggregate, employee ?? long.MaxValue);
        if (maximum < terms.MinimumCreditLimitRial) reasons.Add("CREDIT_CAPACITY_UNAVAILABLE");
        var facts = new RiskFacts(customer.Status == "Active", customer.HasApprovedVerification,
            !string.IsNullOrWhiteSpace(customer.FirstName) && !string.IsNullOrWhiteSpace(customer.LastName), customer.Status != "Suspended",
            terms.Status == "Active", eligibility.Eligible && policyEffective, terms.MinimumCreditLimitRial, terms.MaximumCreditLimitRial,
            isCorporate, program is not null, program is not null, agreement is not null, program is not null, employee, aggregate,
            maximum >= terms.MinimumCreditLimitRial, !incompatible, !duplicate, true, terms.RequiresManualApproval);
        return new(terms, customer, agreement, program, maximum, reasons.ToImmutable(), facts);
    }

    private async Task<long> Remaining(string scope, Guid id, long ceiling, CancellationToken ct)
    {
        var position = await exposure.GetExposureAsync(scope, id, ct);
        var headroom = (long)Math.Clamp(ceiling - Math.Max(ReadRial(position.ApprovedLimitRial), Outstanding(position)), 0, ceiling);
        return Remaining(headroom, position);
    }

    private static long Remaining(long available, ExposureView position)
    {
        if (position.AllocatedLimitCeilingRial is { } allocation)
            available = (long)Math.Clamp(ReadRial(allocation) - ReadRial(position.ApprovedLimitRial), 0, available);
        if (position.ExposureCeilingRial is { } exposureCeiling)
            available = (long)Math.Clamp(ReadRial(exposureCeiling) - Outstanding(position), 0, available);
        return available;
    }

    private static decimal Outstanding(ExposureView position) => ReadRial(position.UtilizedRial) + ReadRial(position.ReservedRial);
    private static decimal ReadRial(string amount) => decimal.Parse(amount, NumberStyles.None, CultureInfo.InvariantCulture);

    public async Task<RiskFacts?> GetFactsAsync(Guid customerId, Guid productVersionId, long requestedAmountRial, CancellationToken ct)
    {
        var product = await catalog.GetVersionAsync(productVersionId, ct);
        var customer = await customers.GetForCustomerAsync(customerId, false, ct);
        if (product is null || customer is null) return null;
        var type = product.Segment == "Corporate" ? CreditApplicationType.Corporate : CreditApplicationType.Individual;
        // The simulation request has no organization selection. Never infer a corporate grant from membership alone.
        return (await Evaluate(customer, product, type, null, null, Guid.Empty, time.GetUtcNow(), ct)).Facts;
    }

    internal async Task<CreditOffer> Preview(Current current, CreditApplicationType type, DateTimeOffset now, CancellationToken ct,
        string? organizationName = null)
    {
        var maximum = await MaximumEligible(current, now, ct);
        return Offer(current.Terms, type, current.Maximum, current.Reasons, current.Program, organizationName) with
        {
            MaximumEligibleAmountRial = maximum is { } amount ? Rial(amount) : null
        };
    }

    internal async Task<long?> MaximumEligible(Current current, DateTimeOffset now, CancellationToken ct)
    {
        if (!current.Reasons.IsEmpty) return null;
        var riskMaximum = await riskPreview.GetMaximumEligibleLimitAsync(current.Terms.RiskPolicyVersionId, current.Facts, now, ct);
        if (riskMaximum is not { } allowed) return null;
        var maximum = Math.Min(current.Maximum, allowed);
        return maximum >= current.Terms.MinimumCreditLimitRial ? maximum : null;
    }

    internal static CreditOffer Offer(ProductTerms p, CreditApplicationType type, long max, ImmutableArray<string> reasons,
        EligibleProgramConfiguration? program = null, string? organizationName = null) => new(p.ProductId, p.VersionId, p.Code,
        p.DisplayName, p.ProductType, type.ToString(), program?.OrganizationId, organizationName, program?.MembershipId,
        program?.ProgramId, program?.ProgramName, Rial(p.MinimumCreditLimitRial), Rial(max), p.CreditValidityDays, p.IsRevolving,
        p.InstallmentCount, p.InitialPaymentBasisPoints, p.RepaymentFrequency, p.FirstPaymentTiming, p.GracePeriodDays, reasons.IsEmpty, reasons);

    internal static string Rial(long amount) => amount.ToString(CultureInfo.InvariantCulture);
    private static CreditApplicationException Missing() => new("credit.application_selection_not_found", 404);
}
