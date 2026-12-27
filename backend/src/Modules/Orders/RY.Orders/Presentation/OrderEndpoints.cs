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
        var operations = app.MapGroup("/api/v1/admin/orders").RequireAuthorization("Admin", "orders.read").WithTags("Order operations");
        operations.MapGet("", (int? page, IOperatorOrders orders, CancellationToken ct) => orders.Recent(page ?? 1, ct));
        operations.MapGet("/{id:guid}", async (Guid id, IOperatorOrders orders, CancellationToken ct) =>
            await orders.Find(id, ct) is { } row ? Results.Ok(row) : Results.NotFound());
        var refundReads = app.MapGroup("/api/v1/admin/orders/refunds").RequireAuthorization("Admin", "payments.read").WithTags("Refund operations");
        refundReads.MapGet("", (int? page, Guid? orderId, IRefunds refunds, CancellationToken ct) =>
            refunds.OperatorList(page ?? 1, orderId, ct));
        refundReads.MapGet("/{id:guid}", async (Guid id, IRefunds refunds, CancellationToken ct) =>
            await refunds.OperatorDetail(id, ct) is { } row ? Results.Ok(row) : Results.NotFound());
        var recovery = app.MapGroup("/api/v1/admin/orders/late-receipts").RequireAuthorization("Admin", "payments.inquire")
            .WithTags("Development checkout recovery");
        recovery.MapGet("", (IRefunds refunds, CancellationToken ct) => refunds.LateReceipts(ct));
        recovery.MapPost("/{id:guid}/authorize", (Guid id, IRefunds refunds, ClaimsPrincipal user, CancellationToken ct) =>
            refunds.AuthorizeLateRefund(Actor(user), id, ct));
        app.MapPost("/api/v1/admin/orders/refunds/{id:guid}/retry-cash", (Guid id, CashRetryInput input, HttpContext http,
            IRefunds refunds, CancellationToken ct) => refunds.RetryCash(Actor(http.User), id,
                http.Request.Headers["Idempotency-Key"].ToString(), input, ct))
            .RequireAuthorization("Admin", "payments.refund.retry").WithTags("Development refund recovery");
        app.MapPost("/api/v1/customers/me/checkout", (CheckoutCommand input, ICheckout checkout, ClaimsPrincipal user, CancellationToken ct) =>
            checkout.Handle(Actor(user), input, ct)).RequireAuthorization("Customer").WithTags("Development checkout");
        var purchases = app.MapGroup("/api/v1/customers/me/purchases").RequireAuthorization("Customer").WithTags("Customer purchases");
        purchases.MapGet("", (int? page, ICustomerPurchases desk, ClaimsPrincipal user, CancellationToken ct) =>
            desk.List(Actor(user), page ?? 1, ct));
        purchases.MapGet("/{id:guid}", async (Guid id, ICustomerPurchases desk, ClaimsPrincipal user, CancellationToken ct) =>
            await desk.Find(Actor(user), id, ct) is { } row ? Results.Ok(row) : Results.NotFound());
        purchases.MapGet("/{id:guid}/initial-payment-receipt", async (Guid id, ICustomerPurchases desk, ClaimsPrincipal user, CancellationToken ct) =>
            await desk.Receipt(Actor(user), id, ct) is { } row ? Results.Ok(row) : Results.NotFound());
        var group = app.MapGroup("/api/v1/merchant/orders").WithTags("Merchant orders").RequireAuthorization("Merchant");
        group.MapPost("", (Guid merchantId, Invoice invoice, ISalesDesk desk, HttpContext http, CancellationToken ct) =>
            desk.Create(Actor(http.User), merchantId, invoice, http.Request.Headers["Idempotency-Key"].ToString(), ct));
        group.MapGet("", (Guid merchantId, int? page, bool? confirmed, string? reference, string? status, Guid? branchId, Guid? terminalId,
            DateOnly? from, DateOnly? through, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            desk.List(Actor(user), merchantId, null, page ?? 1, ct, confirmed == true, new(reference, status, branchId, terminalId, from, through)));
        group.MapGet("/overview", (Guid merchantId, int? days, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            desk.Overview(Actor(user), merchantId, days ?? 30, ct));
        group.MapGet("/{orderId:guid}", async (Guid merchantId, Guid orderId, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            (await desk.List(Actor(user), merchantId, orderId, 1, ct)).SingleOrDefault() is { } row ? Results.Ok(row) : Results.NotFound());
        group.MapPost("/{orderId:guid}/cancel", (Guid merchantId, Guid orderId, ISalesDesk desk, ClaimsPrincipal user, CancellationToken ct) =>
            desk.Cancel(Actor(user), merchantId, orderId, ct));
        group.MapPost("/{orderId:guid}/refunds", (Guid merchantId, Guid orderId, RefundInput input, IRefunds refunds, HttpContext http, CancellationToken ct) =>
            refunds.Request(Actor(http.User), merchantId, orderId, http.Request.Headers["Idempotency-Key"].ToString(), input, null, ct));
        group.MapGet("/{orderId:guid}/refunds", (Guid merchantId, Guid orderId, IRefunds refunds, ClaimsPrincipal user, CancellationToken ct) =>
            refunds.List(Actor(user), merchantId, orderId, null, ct));
        group.MapGet("/{orderId:guid}/refund-options", (Guid merchantId, Guid orderId, IRefunds refunds, ClaimsPrincipal user, CancellationToken ct) =>
            refunds.Options(Actor(user), merchantId, orderId, ct));
        group.MapGet("/{orderId:guid}/refunds/{refundId:guid}/attempts", (Guid merchantId, Guid orderId, Guid refundId,
            IRefunds refunds, ClaimsPrincipal user, CancellationToken ct) =>
            refunds.CashAttempts(Actor(user), merchantId, orderId, refundId, null, ct));
    }
}
