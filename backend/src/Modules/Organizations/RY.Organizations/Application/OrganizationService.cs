using System.Globalization;
using RY.Audit.Contracts;
using RY.Customers.Contracts;
using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal sealed partial class OrganizationService(IOrganizationsStore store, IVerifiedCustomerLookup customers,
    IAuditWriter audit, TimeProvider clock)
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    private DateTimeOffset Now => clock.GetUtcNow();
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, Tehran).DateTime);

    public async Task<OrganizationView> SaveOrganization(Guid? id, OrganizationInput input, Guid actor, CancellationToken ct)
    {
        var profile = OrganizationValidation.Organization(input);
        if (id is { } orgId) await store.LockOrganizationAsync(orgId, ct);
        await store.LockRegistrationAsync(profile.NationalIdentifier, ct);
        var org = id is { } existing ? await FindOrganization(existing, ct) : null;
        if (org is not null) CheckVersion(org, input.Version);
        if (await store.AnyAsync(store.Organizations.Where(x => x.Id != id && x.Profile.NationalIdentifier == profile.NationalIdentifier), ct))
            throw OrganizationError.Conflict("organization.duplicate_identifier");
        if (org is null)
        {
            org = new Organization("RY-O-" + (await store.NextNumberAsync(ct)).ToString("D8", CultureInfo.InvariantCulture), profile, Now);
            store.Stage(org);
        }
        else Require(org.Edit(profile, Now));
        await Complete(org.Id, org.Id, null, actor, id is null ? "OrganizationCreated" : "OrganizationEdited", ct);
        return View(org);
    }

    public async Task<OrganizationView> ChangeOrganization(Guid id, string action, VersionInput input, Guid actor, CancellationToken ct)
    {
        await store.LockOrganizationAsync(id, ct);
        var org = await FindOrganization(id, ct);
        CheckVersion(org, input.Version);
        var reason = Reason(input, action is "reject" or "suspend");
        Require(org.Transition(action, Now));
        await Complete(id, id, null, actor, Action("Organization", action), ct, reason);
        return View(org);
    }

    public async Task<ContractView> SaveAgreement(Guid orgId, Guid? id, bool revision, ContractInput input, Guid actor, CancellationToken ct)
    {
        var terms = OrganizationValidation.Agreement(input);
        await store.LockOrganizationAsync(orgId, ct);
        var org = await FindOrganization(orgId, ct);
        var agreement = id is { } key ? await FindAgreement(orgId, key, ct) : null;
        if (agreement is not null) CheckVersion(agreement, input.Version);
        if (agreement is null || revision)
        {
            if (revision)
            {
                Require(agreement is not null && agreement.Status != AgreementStatus.Draft);
                var existing = await store.ListAsync(store.Agreements.Where(x => x.OrganizationId == orgId &&
                    x.ContractNumber == agreement!.ContractNumber).OrderByDescending(x => x.Revision).Take(1), ct);
                Require(existing[0].Id == agreement!.Id);
            }
            var number = agreement?.ContractNumber ?? org.Number + "-A" + (await store.NextNumberAsync(ct)).ToString(CultureInfo.InvariantCulture);
            agreement = new OrganizationAgreement(orgId, number, (agreement?.Revision ?? 0) + 1, terms, Now);
            store.Stage(agreement);
        }
        else Require(agreement.Edit(terms, Now));
        await Complete(orgId, agreement.Id, null, actor, revision ? "ContractVersionCreated" : id is null ? "ContractCreated" : "ContractEdited", ct);
        return View(agreement);
    }

    public async Task<ContractView> ChangeAgreement(Guid orgId, Guid id, string action, VersionInput input, Guid actor, CancellationToken ct)
    {
        await store.LockOrganizationAsync(orgId, ct);
        var org = await FindOrganization(orgId, ct);
        var agreement = await FindAgreement(orgId, id, ct);
        CheckVersion(agreement, input.Version);
        var reason = Reason(input);
        var today = Today;
        if (action is "approve" or "activate")
        {
            Require(org.Status is OrganizationStatus.Active or OrganizationStatus.PendingReview);
            var other = await store.ListAsync(store.Agreements.Where(x => x.OrganizationId == orgId && x.Id != id &&
                (x.Status == AgreementStatus.Approved || x.Status == AgreementStatus.Active || x.ActivatedOn != null)), ct);
            var start = agreement.Terms.EffectiveFrom > today ? agreement.Terms.EffectiveFrom : today;
            if (other.Any(x =>
            {
                var end = x.ClosedOn is { } closed && (x.Terms.EffectiveTo is null || closed < x.Terms.EffectiveTo) ? closed : x.Terms.EffectiveTo;
                return (end is null || x.Terms.EffectiveFrom < end) && Dates.Overlaps(start, agreement.Terms.EffectiveTo, x.Terms.EffectiveFrom, end);
            })) throw OrganizationError.Conflict("organization.contract_overlap");
        }
        Require(agreement.Transition(action, actor, today, Now));
        await Complete(orgId, id, null, actor, Action("Contract", action), ct, reason);
        return View(agreement);
    }

    public async Task<ProgramView> SaveProgram(Guid orgId, Guid? id, ProgramInput input, Guid actor, CancellationToken ct)
    {
        var terms = OrganizationValidation.Program(input);
        await store.LockOrganizationAsync(orgId, ct);
        var contract = await FindAgreement(orgId, input.OrganizationContractId, ct);
        if (!terms.Compatible(contract.Terms)) throw OrganizationError.Invalid("programTerms");
        var program = id is { } key ? await FindProgram(orgId, key, ct) : null;
        if (program is not null) CheckVersion(program, input.Version);
        if (await store.AnyAsync(store.Programs.Where(x => x.OrganizationId == orgId && x.Id != id && x.Terms.ProgramCode == terms.ProgramCode), ct))
            throw OrganizationError.Conflict("organization.duplicate_program_code");
        if (program is null) { program = new OrganizationProgram(orgId, contract.Id, terms, Now); store.Stage(program); }
        else Require(program.Edit(contract.Id, terms, Now));
        await Complete(orgId, program.Id, null, actor, id is null ? "ProgramCreated" : "ProgramEdited", ct);
        return View(program);
    }

    public async Task<ProgramView> ChangeProgram(Guid orgId, Guid id, string action, VersionInput input, Guid actor, CancellationToken ct)
    {
        await store.LockOrganizationAsync(orgId, ct);
        var org = await FindOrganization(orgId, ct);
        var program = await FindProgram(orgId, id, ct);
        CheckVersion(program, input.Version);
        var reason = Reason(input);
        if (action == "activate")
        {
            var contract = await FindAgreement(orgId, program.OrganizationContractId, ct);
            Require(org.Status == OrganizationStatus.Active && contract.Status == AgreementStatus.Active && program.Terms.Compatible(contract.Terms));
        }
        Require(program.Transition(action, Today, Now));
        await Complete(orgId, id, null, actor, Action("Program", action), ct, reason);
        return View(program);
    }

    public Task<Organization> FindOrganization(Guid id, CancellationToken ct) => Find(store.Organizations.Where(x => x.Id == id), ct);
    private Task<OrganizationAgreement> FindAgreement(Guid org, Guid id, CancellationToken ct) => Find(store.Agreements.Where(x => x.OrganizationId == org && x.Id == id), ct);
    private Task<OrganizationProgram> FindProgram(Guid org, Guid id, CancellationToken ct) => Find(store.Programs.Where(x => x.OrganizationId == org && x.Id == id), ct);
    private Task<EmployeeMembership> FindEmployee(Guid org, Guid id, CancellationToken ct) => Find(store.Employees.Where(x => x.OrganizationId == org && x.Id == id), ct);
    private async Task<T> Find<T>(IQueryable<T> query, CancellationToken ct) where T : class => await store.SingleAsync(query, ct) ?? throw OrganizationError.Missing();
    private static void Require(bool valid) { if (!valid) throw OrganizationError.Conflict(); }
    private static void CheckVersion(OrganizationRecord entity, int? version)
    {
        if (version is null or < 1) throw OrganizationError.Invalid("version");
        if (version != entity.Version) throw OrganizationError.Conflict("organization.concurrency_conflict");
    }
    private static string? Reason(VersionInput input, bool required = false) =>
        OrganizationValidation.Text(input.Reason, 500, "reason", required) is null ? null : "operator_reason_supplied";
    private static string Action(string resource, string action) => resource + char.ToUpperInvariant(action[0]) + action[1..];
    private void History(Guid org, Guid target, Guid? employee, Guid actor, string action, string? reason = null) =>
        store.Record(new OrganizationHistory(Guid.NewGuid(), org, employee, target, actor, action, Now, reason));
    private async Task Complete(Guid org, Guid target, Guid? employee, Guid actor, string action, CancellationToken ct, string? reason = null)
    {
        History(org, target, employee, actor, action, reason);
        await store.SaveChangesAsync(ct);
        await audit.WriteAsync("Organizations", action, employee is null ? (org == target ? "Organization" : action.StartsWith("Contract", StringComparison.Ordinal) ? "OrganizationContract" : "OrganizationProgram") : "EmployeeMembership",
            target, reasonCode: reason, actorId: actor);
    }
    private static string Amount(long value) => value.ToString(CultureInfo.InvariantCulture);
}
