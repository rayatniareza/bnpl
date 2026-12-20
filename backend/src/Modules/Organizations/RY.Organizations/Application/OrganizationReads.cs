using System.Linq.Expressions;
using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal sealed partial class OrganizationService
{
    public async Task<OrganizationMetrics> Metrics(CancellationToken ct) => new(
        await store.CountAsync(store.Organizations, ct),
        await store.CountAsync(store.Organizations.Where(x => x.Status == OrganizationStatus.Active), ct),
        await store.CountAsync(store.Employees.Where(x => x.MembershipStatus != MembershipStatus.Terminated), ct),
        await store.CountAsync(store.Employees.Where(x => x.LinkingStatus == LinkingStatus.Conflict && x.MembershipStatus != MembershipStatus.Terminated), ct));

    public async Task<OrganizationView> OrganizationDetails(Guid id, CancellationToken ct) => View(await FindOrganization(id, ct));
    public async Task<ContractView> AgreementDetails(Guid org, Guid id, CancellationToken ct) => View(await FindAgreement(org, id, ct));
    public async Task<ProgramView> ProgramDetails(Guid org, Guid id, CancellationToken ct) => View(await FindProgram(org, id, ct));
    public async Task<EmployeeView> EmployeeDetails(Guid org, Guid id, CancellationToken ct) => View(await FindEmployee(org, id, ct));

    public Task<OrganizationPage<OrganizationView>> Organizations(OrganizationFilter f, CancellationToken ct)
    {
        var q = store.Organizations;
        if (Status<OrganizationStatus>(f) is { } status) q = q.Where(x => x.Status == status);
        if (Search(f) is { } s) q = q.Where(x => x.Number.Contains(s) || x.Profile.DisplayName.Contains(s) || x.Profile.LegalName.Contains(s));
        var ordered = f.Sort switch
        {
            "organizationNumber" => Order(q, x => x.Number, f), "displayName" => Order(q, x => x.Profile.DisplayName, f),
            "status" => Order(q, x => x.Status, f), _ => Order(q, x => x.CreatedAtUtc, f)
        };
        return Page(ordered.ThenBy(x => x.Id), f, View, ct);
    }

    public async Task<OrganizationPage<ContractView>> Agreements(Guid org, OrganizationFilter f, CancellationToken ct)
    {
        await FindOrganization(org, ct);
        var q = store.Agreements.Where(x => x.OrganizationId == org);
        if (Status<AgreementStatus>(f) is { } status) q = q.Where(x => x.Status == status);
        if (Search(f) is { } s) q = q.Where(x => x.ContractNumber.Contains(s));
        var ordered = f.Sort switch
        {
            "contractNumber" => Order(q, x => x.ContractNumber, f), "status" => Order(q, x => x.Status, f),
            "effectiveFrom" => Order(q, x => x.Terms.EffectiveFrom, f), _ => Order(q, x => x.CreatedAtUtc, f)
        };
        return await Page(ordered.ThenBy(x => x.Id), f, View, ct);
    }

    public async Task<OrganizationPage<ProgramView>> Programs(Guid org, OrganizationFilter f, CancellationToken ct)
    {
        await FindOrganization(org, ct);
        var q = store.Programs.Where(x => x.OrganizationId == org);
        if (Status<ProgramStatus>(f) is { } status) q = q.Where(x => x.Status == status);
        if (Search(f) is { } s) q = q.Where(x => x.Terms.ProgramCode.Contains(s) || x.Terms.ProgramName.Contains(s));
        var ordered = f.Sort switch
        {
            "programCode" => Order(q, x => x.Terms.ProgramCode, f), "programName" => Order(q, x => x.Terms.ProgramName, f),
            "status" => Order(q, x => x.Status, f), _ => Order(q, x => x.CreatedAtUtc, f)
        };
        return await Page(ordered.ThenBy(x => x.Id), f, View, ct);
    }

    public async Task<OrganizationPage<EmployeeView>> Employees(Guid org, bool conflicts, OrganizationFilter f, CancellationToken ct)
    {
        await FindOrganization(org, ct);
        var q = store.Employees.Where(x => x.OrganizationId == org);
        if (conflicts) q = q.Where(x => x.LinkingStatus == LinkingStatus.Conflict && x.MembershipStatus != MembershipStatus.Terminated);
        if (Status<MembershipStatus>(f) is { } status) q = q.Where(x => x.MembershipStatus == status);
        if (Search(f) is { } s) q = q.Where(x => x.Profile.EmployeeNumber.Contains(s) || x.Profile.FirstName.Contains(s) || x.Profile.LastName.Contains(s));
        var ordered = f.Sort switch
        {
            "employeeNumber" => Order(q, x => x.Profile.EmployeeNumber, f), "lastName" => Order(q, x => x.Profile.LastName, f),
            "status" => Order(q, x => x.MembershipStatus, f), _ => Order(q, x => x.CreatedAtUtc, f)
        };
        return await Page(ordered.ThenBy(x => x.Id), f, View, ct);
    }

    public async Task<OrganizationPage<OrganizationHistory>> Activities(Guid org, Guid? id, OrganizationFilter f, CancellationToken ct)
    {
        await FindOrganization(org, ct);
        if (id is { } key) await FindEmployee(org, key, ct);
        var q = store.History.Where(x => x.OrganizationId == org && (id == null || x.EmployeeId == id));
        if (Search(f) is { } s) q = q.Where(x => x.Action.Contains(s));
        return await Page(Order(q, x => x.OccurredAtUtc, f).ThenBy(x => x.Id), f, x => x, ct);
    }

    private async Task<OrganizationPage<R>> Page<T, R>(IQueryable<T> query, OrganizationFilter f, Func<T, R> view, CancellationToken ct)
    {
        var page = f.Page ?? 1;
        var size = f.PageSize ?? 20;
        if (page is < 1 or > 10000 || size is < 1 or > 100) throw OrganizationError.Invalid("page");
        var total = await store.CountAsync(query, ct);
        var rows = await store.ListAsync(query.Skip((page - 1) * size).Take(size), ct);
        return new(rows.Select(view).ToArray(), total, page, size);
    }
    private static IOrderedQueryable<T> Order<T, K>(IQueryable<T> q, Expression<Func<T, K>> key, OrganizationFilter f) =>
        string.Equals(f.Direction, "asc", StringComparison.OrdinalIgnoreCase) ? q.OrderBy(key) : q.OrderByDescending(key);
    private static string? Search(OrganizationFilter f) => OrganizationValidation.Text(f.Search, 120, "search");
    private static T? Status<T>(OrganizationFilter f) where T : struct, Enum => string.IsNullOrWhiteSpace(f.Status) ? null :
        Enum.TryParse<T>(f.Status, true, out var s) && Enum.IsDefined(s) ? s : throw OrganizationError.Invalid("status");

    private static OrganizationView View(Organization x) => new(x.Id, x.Number, x.Profile.LegalName, x.Profile.DisplayName,
        x.Profile.NationalIdentifier, x.Profile.RegistrationNumber, x.Profile.EconomicCode, x.Profile.OrganizationType, x.Profile.Industry,
        x.Profile.RepresentativeName, x.Profile.RepresentativeMobile, x.Profile.ContactPhone, x.Profile.Email, x.Profile.Province,
        x.Profile.City, x.Profile.Address, x.Profile.PostalCode, x.Profile.MerchantId, x.Status.ToString(), x.VerificationStatus, x.CreatedAtUtc, x.UpdatedAtUtc, x.Version);
    private static ContractView View(OrganizationAgreement x) => new(x.Id, x.OrganizationId, x.ContractNumber, x.Revision,
        x.Version, x.Terms.EffectiveFrom, x.Terms.EffectiveTo, x.Status.ToString(), x.Terms.MaximumEmployees,
        Amount(x.Terms.AggregateExposureCeilingRial), Amount(x.Terms.DefaultEmployeeCeilingRial), x.Terms.GuaranteeType.ToString(),
        x.Terms.RepaymentResponsibility.ToString(), x.Terms.FundingResponsibility.ToString(), x.Terms.ContractDocumentId, x.ApprovedBy, x.ApprovedAtUtc);
    private static ProgramView View(OrganizationProgram x) => new(x.Id, x.OrganizationId, x.OrganizationContractId,
        x.Terms.ProgramCode, x.Terms.ProgramName, x.Terms.Description, Amount(x.Terms.DefaultEmployeeCeilingRial), Amount(x.Terms.MaximumEmployeeCeilingRial),
        Amount(x.Terms.AggregateProgramCeilingRial), x.Terms.EffectiveFrom, x.Terms.EffectiveTo, x.Terms.EligibilityDescription, x.Status.ToString(), x.Version);
    private static EmployeeView View(EmployeeMembership x) => new(x.Id, x.OrganizationId, x.CustomerId, x.Profile.EmployeeNumber,
        x.Profile.FirstName, x.Profile.LastName, x.Profile.Mobile, x.Profile.NationalId is { } id ? "******" + id[6..] : null,
        x.Profile.Department, x.Profile.Position, x.Profile.EmploymentStartDate, x.Profile.EmploymentEndDate, x.Profile.ProgramId,
        x.Profile.ConfiguredCeilingRial is { } amount ? Amount(amount) : null, x.MembershipStatus.ToString(), x.LinkingStatus.ToString(),
        x.CreatedAtUtc, x.UpdatedAtUtc, x.Version);
}
