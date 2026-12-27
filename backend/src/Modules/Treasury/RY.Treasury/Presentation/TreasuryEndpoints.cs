using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Treasury.Application;

namespace RY.Treasury.Presentation;

internal static class TreasuryEndpoints
{
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    internal static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/treasury").RequireAuthorization("Admin", "treasury.read").WithTags("Development treasury");
        group.MapGet("/allocations/{orderId:guid}", (Guid orderId, int? page, IOrderAllocationsQuery query, CancellationToken ct) =>
            query.ListAsync(orderId, page ?? 1, ct));
        group.MapGet("/sources", (ITreasuryOperations treasury, CancellationToken ct) => treasury.Sources(ct));
        group.MapPost("/sources", (SourceInput input, ClaimsPrincipal user, ITreasuryOperations treasury, CancellationToken ct) =>
            treasury.Define(Actor(user), input, ct)).RequireAuthorization("treasury.prepare");
        group.MapGet("/transfers", (ITreasuryOperations treasury, CancellationToken ct) => treasury.Transfers(ct));
        group.MapPost("/transfers", (TransferInput input, HttpContext http, ITreasuryOperations treasury, CancellationToken ct) =>
            treasury.Request(Actor(http.User), input, http.Request.Headers["Idempotency-Key"].ToString(), ct)).RequireAuthorization("treasury.prepare");
        group.MapPost("/transfers/{id:guid}/approve", (Guid id, ClaimsPrincipal user, ITreasuryOperations treasury, CancellationToken ct) =>
            treasury.Approve(Actor(user), id, ct)).RequireAuthorization("treasury.approve");
    }
}
