using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Customers.Contracts;
using RY.Merchants.Contracts;
using RY.Notifications.Application;
using RY.Notifications.Contracts;

namespace RY.Notifications.Presentation;

internal static class InboxEndpoints
{
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    internal static void Map(IEndpointRouteBuilder app)
    {
        var customer = app.MapGroup("/api/v1/customers/me/notifications").RequireAuthorization("Customer").WithTags("Notifications");
        customer.MapGet("", async (ClaimsPrincipal user, ICustomerCreditLookup customers, IInbox inbox, CancellationToken ct) =>
            await customers.GetForIdentityAsync(Actor(user), ct) is { } profile
                ? Results.Ok(await inbox.List(NoticeAudience.Customer, profile.CustomerId, ct)) : Results.NotFound());
        customer.MapPost("/{id:guid}/read", async (Guid id, ClaimsPrincipal user, ICustomerCreditLookup customers, IInbox inbox, CancellationToken ct) =>
            await customers.GetForIdentityAsync(Actor(user), ct) is { } profile && await inbox.MarkRead(NoticeAudience.Customer, profile.CustomerId, id, ct)
                ? Results.NoContent() : Results.NotFound());
        var merchant = app.MapGroup("/api/v1/merchant/notifications").RequireAuthorization("Merchant").WithTags("Notifications");
        // Merchant-wide settlement notices are not shared with branch-restricted operators.
        merchant.MapGet("", async (Guid merchantId, ClaimsPrincipal user, IMerchantSales sales, IInbox inbox, CancellationToken ct) =>
            await sales.ScopeAsync(Actor(user), merchantId, ct) is { CanManageClients: true }
                ? Results.Ok(await inbox.List(NoticeAudience.Merchant, merchantId, ct)) : Results.NotFound());
        merchant.MapPost("/{id:guid}/read", async (Guid merchantId, Guid id, ClaimsPrincipal user, IMerchantSales sales, IInbox inbox, CancellationToken ct) =>
            await sales.ScopeAsync(Actor(user), merchantId, ct) is { CanManageClients: true } && await inbox.MarkRead(NoticeAudience.Merchant, merchantId, id, ct)
                ? Results.NoContent() : Results.NotFound());
    }
}
