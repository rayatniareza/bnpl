using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Crm.Application;

namespace RY.Crm.Presentation;

internal static class Customer360Endpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/crm").WithTags("Customer 360").RequireAuthorization("AdminSession");
        Gate(group.MapPost("/customer-lookup", async (CustomerLookupRequest request, IValidator<CustomerLookupRequest> validator,
            Customer360Queries queries, ClaimsPrincipal user, CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);
            return await queries.LookupAsync(Actor(user), request, ct);
        }).Produces<CustomerLookupPage>().ProducesProblem(400), "CustomerLookup", "crm.customers.lookup");

        Gate(group.MapGet("/customers/{id:guid}", async (Guid id, Customer360Queries queries, ClaimsPrincipal user, CancellationToken ct) =>
            Found(await queries.ProfileAsync(Actor(user), id, ct))).Produces<CustomerHeader>().ProducesProblem(404),
            "CustomerProfile", "crm.customers.read");

        Gate(group.MapGet("/customers/{id:guid}/sections/kyc", async (Guid id, Customer360Queries queries, ClaimsPrincipal user, CancellationToken ct) =>
            Found(await queries.KycAsync(Actor(user), id, ct))).Produces<CustomerKyc>().ProducesProblem(404),
            "CustomerKyc", "crm.customers.read", "crm.customers.kyc_read", "customers.kyc.read");

        Gate(group.MapGet("/customers/{id:guid}/sections/lending", async (Guid id, int? page, Customer360Queries queries, ClaimsPrincipal user, CancellationToken ct) =>
            (page ?? 1) is < 1 or > Customer360Queries.MaximumLoanPage ? Problem(400, "crm.invalid_page") :
                Found(await queries.LendingAsync(Actor(user), id, page ?? 1, ct)))
            .Produces<CustomerLendingPage>().ProducesProblem(400).ProducesProblem(404),
            "CustomerLending", "crm.customers.read", "crm.customers.financial_read", "lending.read");
    }

    private static void Gate(RouteHandlerBuilder route, string action, params string[] policies)
    {
        route.ProducesProblem(401).ProducesProblem(403).ProducesProblem(429).ProducesProblem(503);
        route.AddEndpointFilter(async (context, next) =>
        {
            var user = context.HttpContext.User;
            var actor = Actor(user);
            if (actor == Guid.Empty) return Problem(403, "crm.access_denied");
            var services = context.HttpContext.RequestServices;
            var authorization = services.GetRequiredService<IAuthorizationService>();
            var required = new List<string> { "Admin", "customers.read" };
            required.AddRange(policies);
            if (context.Arguments.OfType<CustomerLookupRequest>().Any(x => x.Kind == "mobile")) required.Add("customers.read_sensitive");
            foreach (var policy in required)
            {
                if ((await authorization.AuthorizeAsync(user, policy)).Succeeded) continue;
                await services.GetRequiredService<Customer360Queries>().AuditAsync(actor, action, null, "Denied",
                    context.HttpContext.RequestAborted, policy == "Admin" ? "admin_not_ready" : "permission_required");
                return Problem(403, "crm.access_denied");
            }
            return await next(context);
        });
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private static IResult Found<T>(T? value) where T : class => value is null ? Problem(404, "crm.customer_not_found") : Results.Ok(value);
    private static IResult Problem(int status, string code) => Results.Problem(statusCode: status,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
