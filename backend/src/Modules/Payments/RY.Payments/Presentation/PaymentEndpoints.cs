using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Payments.Contracts;

namespace RY.Payments.Presentation;

internal static class PaymentEndpoints
{
    private static object View(PaymentResult item) => new
    {
        item.Id, Purpose = item.Purpose.ToString(), item.BusinessId, item.PartyId,
        AmountRial = item.AmountRial.ToString(CultureInfo.InvariantCulture), Currency = "IRR",
        Status = item.Status.ToString(), item.EvidenceId, item.ProviderReference, item.CreatedAtUtc
    };

    internal static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/payments").WithTags("Development payments")
            .RequireAuthorization("Admin", "payments.read");
        group.MapGet("", async (PaymentStatus? status, int? page, IPaymentOperations payments, CancellationToken ct) =>
            (await payments.RecentAsync(status, page ?? 1, ct)).Select(View));
        group.MapGet("/{id:guid}", async (Guid id, IPaymentOperations payments, CancellationToken ct) =>
            await payments.FindAsync(id, ct) is { } result ? Results.Ok(View(result)) : Results.NotFound());
        group.MapPost("/{id:guid}/inquire", async (Guid id, IPaymentOperations payments, CancellationToken ct) =>
            View(await payments.InquireAsync(id, ct))).RequireAuthorization("payments.inquire");
    }
}
