using RY.Customers.Contracts;
using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal sealed partial class OrganizationService
{
    public async Task<EmployeeView> SaveEmployee(Guid orgId, Guid? id, EmployeeInput input, Guid actor, CancellationToken ct)
    {
        await store.LockOrganizationAsync(orgId, ct);
        await FindOrganization(orgId, ct);
        var member = id is { } key ? await FindEmployee(orgId, key, ct) : null;
        if (member is not null) CheckVersion(member, input.Version);
        if (!OrganizationValidation.TryEmployee(input, member?.Profile.NationalId, out var profile, out var field))
            throw OrganizationError.Invalid(field);
        var live = LiveEmployees(orgId).Where(x => x.Id != id);
        if (await store.AnyAsync(live.Where(x => x.Profile.EmployeeNumber == profile.EmployeeNumber ||
                x.Profile.Mobile == profile.Mobile || profile.NationalId != null && x.Profile.NationalId == profile.NationalId), ct))
            throw OrganizationError.Conflict("organization.duplicate_employee");
        await ValidateAssignment(orgId, profile, live, member?.Profile.ProgramId == profile.ProgramId, ct);
        if (member is null) member = await CreateEmployee(orgId, profile, ct);
        else
        {
            var sameIdentity = member.Profile.Mobile == profile.Mobile && member.Profile.NationalId == profile.NationalId;
            var linkingStatus = sameIdentity ? member.LinkingStatus : await Match(profile, ct);
            Require(member.Edit(profile, linkingStatus, Now));
        }
        await Complete(orgId, member.Id, member.Id, actor, id is null ? "EmployeeCreated" : "EmployeeEdited", ct);
        return View(member);
    }

    internal async Task<EmployeeMembership[]> StageEmployeesAsync(Guid orgId, IReadOnlyList<EmployeeProfile> profiles, Guid actor, CancellationToken ct)
    {
        var result = new EmployeeMembership[profiles.Count];
        for (var i = 0; i < profiles.Count; i++)
        {
            result[i] = await CreateEmployee(orgId, profiles[i], ct);
            History(orgId, result[i].Id, result[i].Id, actor, "EmployeeImported");
        }
        return result;
    }

    private async Task<EmployeeMembership> CreateEmployee(Guid orgId, EmployeeProfile profile, CancellationToken ct)
    {
        var member = new EmployeeMembership(orgId, profile, await Match(profile, ct), Now);
        store.Stage(member);
        return member;
    }

    public async Task<EmployeeView> ChangeEmployee(Guid orgId, Guid id, string action, VersionInput input, Guid actor, CancellationToken ct)
    {
        await store.LockOrganizationAsync(orgId, ct);
        var member = await FindEmployee(orgId, id, ct);
        CheckVersion(member, input.Version);
        var reason = Reason(input, action == "terminate");
        var match = action == "reactivate" && member.CustomerId is null ? await Match(member.Profile, ct) : member.LinkingStatus;
        Require(member.Transition(action, match, Now));
        await Complete(orgId, id, id, actor, action == "terminate" ? "EmployeeTerminated" : Action("Employee", action), ct, reason);
        return View(member);
    }

    public async Task<EmployeeView> ReviewMembership(Guid orgId, Guid id, string action, VersionInput input, Guid actor, CancellationToken ct)
    {
        await store.LockOrganizationAsync(orgId, ct);
        var member = await FindEmployee(orgId, id, ct);
        CheckVersion(member, input.Version);
        var reason = Reason(input, action is "reset" or "dismiss");
        var match = await Match(member.Profile, ct);
        Require(member.LinkingStatus == LinkingStatus.Conflict);
        if (action == "dismiss") Require(member.Transition("terminate", match, Now));
        else
        {
            if (action == "reset") Require(match == LinkingStatus.PendingCustomerConfirmation);
            Require(member.Review(match, Now));
        }
        await Complete(orgId, id, id, actor, "MembershipReview" + Action("", action), ct, reason);
        return View(member);
    }

    public async Task<MembershipView[]> CustomerMemberships(Guid actor, bool invitations, Guid? id, CancellationToken ct)
    {
        var identity = await customers.GetByIdentityAsync(actor, ct);
        if (identity is null) return [];
        var query = invitations ? Invitations(identity, Today) : store.Employees.Where(x => x.CustomerId == identity.CustomerId
            && x.LinkingStatus == LinkingStatus.Linked);
        if (id is { } key) query = query.Where(x => x.Id == key);
        var rows = await store.ListAsync(query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id), ct);
        var result = new List<MembershipView>(rows.Length);
        foreach (var row in rows) result.Add(await Membership(row, invitations, ct));
        return result.ToArray();
    }

    public async Task<MembershipView> RespondToInvitation(Guid id, string action, VersionInput input, Guid actor, CancellationToken ct)
    {
        var identity = await customers.GetForConfirmationAsync(actor, ct) ?? throw OrganizationError.Missing();
        var first = await store.SingleAsync(Invitations(identity, Today).Where(x => x.Id == id).Select(x => new { x.OrganizationId }), ct)
            ?? throw OrganizationError.Missing();
        await store.LockOrganizationAsync(first.OrganizationId, ct);
        var member = await Find(Invitations(identity, Today).Where(x => x.Id == id), ct);
        CheckVersion(member, input.Version);
        if (action == "confirm")
        {
            if (await store.AnyAsync(LiveEmployees(member.OrganizationId).Where(x => x.Id != id && x.CustomerId == identity.CustomerId), ct))
                throw OrganizationError.Conflict("organization.duplicate_employee");
            Require(member.Confirm(identity.CustomerId, identity.Mobile, identity.NationalId, Now));
        }
        else if (action == "decline") Require(member.Transition("terminate", member.LinkingStatus, Now));
        else Require(member.Review(LinkingStatus.Conflict, Now));
        await Complete(member.OrganizationId, id, id, actor, action switch
        {
            "confirm" => "MembershipLinked", "decline" => "MembershipDeclined", _ => "MembershipDisputed"
        }, ct);
        return await Membership(member, action != "confirm", ct);
    }

    private IQueryable<EmployeeMembership> Invitations(VerifiedCustomerIdentity identity, DateOnly today)
    {
        var organizations = store.Organizations;
        return store.Employees.Where(x => (x.MembershipStatus == MembershipStatus.Invited || x.MembershipStatus == MembershipStatus.PendingVerification) &&
            (x.LinkingStatus == LinkingStatus.Unlinked || x.LinkingStatus == LinkingStatus.PendingCustomerConfirmation) &&
            x.CustomerId == null && x.Profile.Mobile == identity.Mobile && x.Profile.NationalId == identity.NationalId &&
            (x.Profile.EmploymentEndDate == null || today <= x.Profile.EmploymentEndDate) &&
            organizations.Any(o => o.Id == x.OrganizationId && o.Status == OrganizationStatus.Active));
    }

    private IQueryable<EmployeeMembership> LiveEmployees(Guid orgId) =>
        store.Employees.Where(x => x.OrganizationId == orgId && x.MembershipStatus != MembershipStatus.Terminated);

    private async Task<LinkingStatus> Match(EmployeeProfile profile, CancellationToken ct) => profile.NationalId is null
        ? LinkingStatus.Unlinked
        : (await customers.MatchAsync(profile.Mobile, profile.NationalId, ct)) switch
        {
            VerifiedIdentityMatch.Exact => LinkingStatus.PendingCustomerConfirmation,
            VerifiedIdentityMatch.Conflict => LinkingStatus.Conflict,
            _ => LinkingStatus.Unlinked
        };

    private async Task ValidateAssignment(Guid orgId, EmployeeProfile profile, IQueryable<EmployeeMembership> others,
        bool sameProgram, CancellationToken ct)
    {
        if (profile.ProgramId is not { } id)
        {
            if (profile.ConfiguredCeilingRial is not null) throw OrganizationError.Invalid("configuredCeilingRial");
            return;
        }
        var program = await FindProgram(orgId, id, ct);
        var agreement = await FindAgreement(orgId, program.OrganizationContractId, ct);
        var today = Today;
        if (!sameProgram && (program.Status != ProgramStatus.Active || agreement.Status != AgreementStatus.Active ||
                !program.Terms.Compatible(agreement.Terms) || program.Terms.EffectiveTo <= today || agreement.Terms.EffectiveTo <= today))
            throw OrganizationError.Conflict("organization.program_unavailable");
        if (profile.ConfiguredCeilingRial > program.Terms.MaximumEmployeeCeilingRial)
            throw OrganizationError.Invalid("configuredCeilingRial");
        if (!sameProgram)
        {
            var programs = store.Programs.Where(p => p.OrganizationId == orgId && p.OrganizationContractId == agreement.Id);
            if (await store.CountAsync(others.Where(x => programs.Any(p => p.Id == x.Profile.ProgramId)), ct) >= agreement.Terms.MaximumEmployees)
                throw OrganizationError.Conflict("organization.employee_capacity");
        }
    }

    private async Task<MembershipView> Membership(EmployeeMembership employee, bool invitation, CancellationToken ct)
    {
        var org = await FindOrganization(employee.OrganizationId, ct);
        var program = !invitation && employee.Profile.ProgramId is { } id ? await FindProgram(org.Id, id, ct) : null;
        return new(employee.Id, org.Id, org.Profile.DisplayName, org.Number, employee.Profile.EmployeeNumber,
            employee.MembershipStatus.ToString(), invitation && employee.CanInvite ? LinkingStatus.PendingCustomerConfirmation.ToString() : employee.LinkingStatus.ToString(),
            program?.Terms.ProgramName, invitation ? null : employee.Profile.EmploymentStartDate,
            invitation ? null : employee.Profile.EmploymentEndDate, employee.Version);
    }
}
