using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Orders.Application;
using RY.Orders.Contracts;

namespace RY.Orders.Presentation;

internal static class OrderEndpoints
{
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    internal static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/customers/me/checkout", (CheckoutCommand input, ICheckout checkout, ClaimsPrincipal user, CancellationToken ct) =>
            checkout.Handle(Actor(user), input, ct)).RequireAuthorization("Customer").WithTags("Development checkout");
        var group = app.MapGroup("/api/v1/merchant/orders").WithTags("Merchant orders").RequireAuthorization("Merchant");
        group.MapPost("", (Guid merchantId, Invoice invoice, ISalesDesk desk, HttpContext http, CancellationToken ct) =>
            desk.Create(Actor(http.User), merchantId, invoice, http.Request.Headers["Idempotency-Key"].ToString(), ct));
        group.MapGet("", (Guid merchantId, int? page, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            desk.List(Actor(user), merchantId, null, page ?? 1, ct));
        group.MapGet("/{orderId:guid}", async (Guid merchantId, Guid orderId, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            (await desk.List(Actor(user), merchantId, orderId, 1, ct)).SingleOrDefault() is { } row ? Results.Ok(row) : Results.NotFound());
        group.MapPost("/{orderId:guid}/cancel", (Guid merchantId, Guid orderId, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            desk.Cancel(Actor(user), merchantId, orderId, ct));
    }
}
