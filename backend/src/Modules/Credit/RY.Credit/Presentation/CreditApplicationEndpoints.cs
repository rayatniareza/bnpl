using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Organizations.Contracts;
using RY.Products.Contracts;

namespace RY.Credit.Presentation;

internal static class CreditApplicationEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var customer = endpoints.MapGroup("/api/v1/customers/me/credit").WithTags("Credit applications").RequireAuthorization("Customer");
        customer.MapGet("/products", async (ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.Offers(await Customer(actor, workflow, ct), ct));
        var own = customer.MapGroup("/applications");
        own.MapGet("", async (string? status, string? applicationType, int? page, int? pageSize, ClaimsPrincipal actor,
            CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.List(await Customer(actor, workflow, ct), status, applicationType, null, page, pageSize, false, ct));
        own.MapPost("", async (ApplicationInput input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.SaveDraft(null, await Customer(actor, workflow, ct), Actor(actor), input, ct));
        own.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.GetAsync(id, await Customer(actor, workflow, ct), ct) ?? throw new CreditApplicationException("credit.application_not_found", 404));
        own.MapGet("/{id:guid}/offer", async (Guid id, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.ApplicationOffer(id, await Customer(actor, workflow, ct), ct));
        own.MapPut("/{id:guid}", async (Guid id, ApplicationInput input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.SaveDraft(id, await Customer(actor, workflow, ct), Actor(actor), input, ct));
        own.MapPost("/{id:guid}/submit", async (Guid id, ApplicationSubmission input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.Submit(id, await Customer(actor, workflow, ct), Actor(actor), input, ct));
        own.MapPost("/{id:guid}/withdraw", async (Guid id, ApplicationVersion input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            await workflow.Withdraw(id, await Customer(actor, workflow, ct), Actor(actor), input.Version, ct));

        var admin = endpoints.MapGroup("/api/v1/admin/credit/applications").WithTags("Credit applications")
            .RequireAuthorization("Admin", "credit.applications.read");
        admin.MapGet("", (Guid? customerId, Guid? organizationId, string? status, string? applicationType, int? page, int? pageSize,
            CreditApplicationWorkflow workflow, CancellationToken ct) => workflow.List(customerId, status, applicationType, organizationId, page, pageSize, true, ct));
        admin.MapGet("/{id:guid}", (Guid id, CreditApplicationWorkflow workflow, IProductCatalogQuery catalog, IOrganizationQueries organizations,
            CancellationToken ct) => workflow.Inspect(id, catalog, organizations, ct));
        admin.MapPost("/{id:guid}/assign", (Guid id, ApplicationAssignment input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            workflow.Assign(id, Actor(actor), input, ct)).RequireAuthorization("credit.applications.review");
        admin.MapPost("/{id:guid}/request-information", (Guid id, ApplicationDecision input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow,
            CancellationToken ct) => workflow.Decide(id, Actor(actor), input, false, ct)).RequireAuthorization("credit.applications.review");
        admin.MapPost("/{id:guid}/reject", (Guid id, ApplicationDecision input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            workflow.Decide(id, Actor(actor), input, true, ct)).RequireAuthorization("credit.applications.reject");
        admin.MapPost("/{id:guid}/approve", (Guid id, ApplicationApproval input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            workflow.Approve(id, Actor(actor), input, ct)).RequireAuthorization("credit.applications.approve");
        admin.MapPost("/{id:guid}/activate", (Guid id, ApplicationVersion input, ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
            workflow.Activate(id, Actor(actor), input.Version, ct)).RequireAuthorization("credit.applications.approve");
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
        ? id : throw new UnauthorizedAccessException();
    private static Task<Guid> Customer(ClaimsPrincipal actor, CreditApplicationWorkflow workflow, CancellationToken ct) =>
        workflow.ResolveCustomer(Actor(actor), ct);
}
