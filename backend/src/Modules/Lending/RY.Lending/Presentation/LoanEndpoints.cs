using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Customers.Contracts;
using RY.Lending.Contracts;

namespace RY.Lending.Presentation;

internal static class LoanEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/admin/loans", (ILoanBook loans, Guid? customerId, Guid? id, int? page, CancellationToken ct) =>
            loans.ListAsync(customerId, id, page ?? 1, ct)).RequireAuthorization("Admin", "lending.read").WithTags("Lending");
        app.MapGet("/api/v1/customers/me/loans", async (ILoanBook loans, ICustomerCreditLookup customers, ClaimsPrincipal user,
            Guid? id, int? page, CancellationToken ct) =>
        {
            var profile = await customers.GetForIdentityAsync(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);
            if (profile is null) throw new LendingError("lending.customer_not_found", 404);
            return await loans.ListAsync(profile.CustomerId, id, page ?? 1, ct);
        }).RequireAuthorization("Customer").WithTags("Lending");
    }
}
