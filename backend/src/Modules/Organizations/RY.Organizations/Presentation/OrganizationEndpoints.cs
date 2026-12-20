using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Organizations.Application;

namespace RY.Organizations.Presentation;

internal static class OrganizationEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin/organizations").WithTags("Organizations")
            .RequireAuthorization("Admin", "organizations.read");
        admin.MapGet("", ([AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) => Send(s.Organizations(f, ct)))
            .Produces<OrganizationPage<OrganizationView>>();
        admin.MapGet("/metrics", (OrganizationService s, CancellationToken ct) => Send(s.Metrics(ct))).Produces<OrganizationMetrics>();
        admin.MapPost("", (OrganizationInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveOrganization(null, input, Actor(user), ct))).RequireAuthorization("organizations.manage").Produces<OrganizationView>();

        var org = admin.MapGroup("/{orgId:guid}");
        org.MapGet("", (Guid orgId, OrganizationService s, CancellationToken ct) => Send(s.OrganizationDetails(orgId, ct))).Produces<OrganizationView>();
        org.MapPut("", (Guid orgId, OrganizationInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveOrganization(orgId, input, Actor(user), ct))).RequireAuthorization("organizations.manage").Produces<OrganizationView>();
        foreach (var action in new[] { "submit", "activate", "suspend", "reject" })
            org.MapPost("/" + action, (Guid orgId, VersionInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(s.ChangeOrganization(orgId, action, input, Actor(user), ct))).RequireAuthorization("organizations.manage").Produces<OrganizationView>();

        var contracts = org.MapGroup("/contracts");
        contracts.MapGet("", (Guid orgId, [AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) =>
            Send(s.Agreements(orgId, f, ct))).Produces<OrganizationPage<ContractView>>();
        contracts.MapGet("/{id:guid}", (Guid orgId, Guid id, OrganizationService s, CancellationToken ct) =>
            Send(s.AgreementDetails(orgId, id, ct))).Produces<ContractView>();
        contracts.MapPost("", (Guid orgId, ContractInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveAgreement(orgId, null, false, input, Actor(user), ct))).RequireAuthorization("organizations.contracts.manage").Produces<ContractView>();
        contracts.MapPut("/{id:guid}", (Guid orgId, Guid id, ContractInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveAgreement(orgId, id, false, input, Actor(user), ct))).RequireAuthorization("organizations.contracts.manage").Produces<ContractView>();
        contracts.MapPost("/{id:guid}/versions", (Guid orgId, Guid id, ContractInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveAgreement(orgId, id, true, input, Actor(user), ct))).RequireAuthorization("organizations.contracts.manage").Produces<ContractView>();
        foreach (var action in new[] { "approve", "activate", "expire" })
            contracts.MapPost("/{id:guid}/" + action, (Guid orgId, Guid id, VersionInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(s.ChangeAgreement(orgId, id, action, input, Actor(user), ct))).RequireAuthorization("organizations.contracts.manage").Produces<ContractView>();

        var programs = org.MapGroup("/programs");
        programs.MapGet("", (Guid orgId, [AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) =>
            Send(s.Programs(orgId, f, ct))).Produces<OrganizationPage<ProgramView>>();
        programs.MapGet("/{id:guid}", (Guid orgId, Guid id, OrganizationService s, CancellationToken ct) =>
            Send(s.ProgramDetails(orgId, id, ct))).Produces<ProgramView>();
        programs.MapPost("", (Guid orgId, ProgramInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveProgram(orgId, null, input, Actor(user), ct))).RequireAuthorization("organizations.programs.manage").Produces<ProgramView>();
        programs.MapPut("/{id:guid}", (Guid orgId, Guid id, ProgramInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveProgram(orgId, id, input, Actor(user), ct))).RequireAuthorization("organizations.programs.manage").Produces<ProgramView>();
        foreach (var action in new[] { "activate", "suspend", "expire" })
            programs.MapPost("/{id:guid}/" + action, (Guid orgId, Guid id, VersionInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(s.ChangeProgram(orgId, id, action, input, Actor(user), ct))).RequireAuthorization("organizations.programs.manage").Produces<ProgramView>();

        var employees = org.MapGroup("/employees");
        employees.MapGet("", (Guid orgId, [AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) =>
            Send(s.Employees(orgId, false, f, ct))).Produces<OrganizationPage<EmployeeView>>();
        employees.MapGet("/{id:guid}", (Guid orgId, Guid id, OrganizationService s, CancellationToken ct) =>
            Send(s.EmployeeDetails(orgId, id, ct))).Produces<EmployeeView>();
        employees.MapPost("", (Guid orgId, EmployeeInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveEmployee(orgId, null, input, Actor(user), ct))).RequireAuthorization("organizations.employees.manage").Produces<EmployeeView>();
        employees.MapPut("/{id:guid}", (Guid orgId, Guid id, EmployeeInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
            Send(s.SaveEmployee(orgId, id, input, Actor(user), ct))).RequireAuthorization("organizations.employees.manage").Produces<EmployeeView>();
        foreach (var action in new[] { "suspend", "reactivate", "terminate" })
            employees.MapPost("/{id:guid}/" + action, (Guid orgId, Guid id, VersionInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(s.ChangeEmployee(orgId, id, action, input, Actor(user), ct))).RequireAuthorization("organizations.employees.manage").Produces<EmployeeView>();

        org.MapGet("/history", (Guid orgId, [AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) =>
            Send(s.Activities(orgId, null, f, ct))).Produces<OrganizationPage<OrganizationHistory>>();
        employees.MapGet("/{id:guid}/history", (Guid orgId, Guid id, [AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) =>
            Send(s.Activities(orgId, id, f, ct))).Produces<OrganizationPage<OrganizationHistory>>();

        var conflicts = org.MapGroup("/membership-conflicts").RequireAuthorization("organizations.memberships.review");
        conflicts.MapGet("", (Guid orgId, [AsParameters] OrganizationFilter f, OrganizationService s, CancellationToken ct) =>
            Send(s.Employees(orgId, true, f, ct))).Produces<OrganizationPage<EmployeeView>>();
        foreach (var action in new[] { "recheck", "reset", "dismiss" })
            conflicts.MapPost("/{id:guid}/" + action, (Guid orgId, Guid id, VersionInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(s.ReviewMembership(orgId, id, action, input, Actor(user), ct))).Produces<EmployeeView>();

        var customer = app.MapGroup("/api/v1/customers/me").WithTags("Organization memberships").RequireAuthorization("Customer");
        foreach (var (path, invitations) in new[] { ("/organizations", false), ("/organization-invitations", true) })
        {
            customer.MapGet(path, (ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(s.CustomerMemberships(Actor(user), invitations, null, ct))).Produces<MembershipView[]>();
            customer.MapGet(path + "/{id:guid}", (Guid id, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                Send(Only(s.CustomerMemberships(Actor(user), invitations, id, ct)))).Produces<MembershipView>();
        }
        foreach (var action in new[] { "confirm", "dispute", "decline" })
            customer.MapPost("/organization-invitations/{id:guid}/" + action,
                (Guid id, VersionInput input, ClaimsPrincipal user, OrganizationService s, CancellationToken ct) =>
                    Send(s.RespondToInvitation(id, action, input, Actor(user), ct))).Produces<MembershipView>();
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
        ? id : throw new UnauthorizedAccessException();
    private static async Task<T> Only<T>(Task<T[]> task) => (await task).SingleOrDefault() ?? throw OrganizationError.Missing();

    private static async Task<IResult> Send<T>(Task<T> task)
    {
        try { return Results.Ok(await task); }
        catch (OrganizationError ex)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = ex.Code };
            if (ex.Field is { } field) extensions["errors"] = new Dictionary<string, string[]> { [field] = ["Invalid value."] };
            return Results.Problem(statusCode: ex.Status, extensions: extensions);
        }
    }
}
