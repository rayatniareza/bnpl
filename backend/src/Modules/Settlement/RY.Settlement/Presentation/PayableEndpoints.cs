using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Settlement.Contracts;
using RY.Settlement.Application;

namespace RY.Settlement.Presentation;

internal static class PayableEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/merchant/payables", (Guid merchantId, int? page, ClaimsPrincipal user, IMerchantPayables book, CancellationToken ct) =>
            book.ListAsync(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), merchantId, page ?? 1, ct)).RequireAuthorization("Merchant").WithTags("Settlement");
        app.MapGet("/api/v1/admin/payables", (Guid? merchantId, int? page, IMerchantPayables book, CancellationToken ct) =>
            book.ListAsync(null, merchantId, page ?? 1, ct)).RequireAuthorization("Admin", "settlement.read").WithTags("Settlement");
        var statements = app.MapGroup("/api/v1/merchant/settlement-statements").RequireAuthorization("Merchant").WithTags("Settlement");
        statements.MapGet("", (Guid merchantId, int? page, ClaimsPrincipal user, IMerchantStatements reader, CancellationToken ct) =>
            reader.List(Actor(user), merchantId, page ?? 1, ct));
        statements.MapGet("/{id:guid}", (Guid merchantId, Guid id, int? page, ClaimsPrincipal user, IMerchantStatements reader, CancellationToken ct) =>
            reader.Detail(Actor(user), merchantId, id, page ?? 1, ct));
        app.MapGet("/api/v1/admin/settlement/payables/{orderId:guid}", async (Guid orderId, IOrderPayableQuery query, CancellationToken ct) =>
            new { Payable = await query.FindAsync(orderId, ct) }).RequireAuthorization("Admin", "settlement.read").WithTags("Settlement");
        var batches = app.MapGroup("/api/v1/admin/settlement/batches").RequireAuthorization("Admin", "settlement.read").WithTags("Settlement");
        batches.MapGet("", (IPayouts payouts, CancellationToken ct) => payouts.List(ct));
        batches.MapGet("/{id:guid}", async (Guid id, IPayouts payouts, CancellationToken ct) =>
            await payouts.Detail(id, ct) is { } detail ? Results.Ok(detail) : Results.NotFound());
        batches.MapPost("", (PayoutInput input, HttpContext http, IPayouts payouts, CancellationToken ct) =>
            payouts.Prepare(Actor(http.User), input, http.Request.Headers["Idempotency-Key"].ToString(), ct)).RequireAuthorization("settlement.prepare");
        batches.MapPost("/{id:guid}/approve", (Guid id, ClaimsPrincipal user, IPayouts payouts, CancellationToken ct) =>
            payouts.Approve(Actor(user), id, ct)).RequireAuthorization("settlement.approve");
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
