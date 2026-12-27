using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Payments.Contracts;
using RY.Payments.Application;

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
        group.MapPost("/{id:guid}/deposit", (Guid id, ClaimsPrincipal user, IPspDeposits deposits, CancellationToken ct) =>
            deposits.Request(id, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), ct))
            .RequireAuthorization("payments.deposit");
        group.MapGet("/{id:guid}/deposit", async (Guid id, IPspDeposits deposits, CancellationToken ct) =>
            Results.Ok(new { Deposit = await deposits.Find(id, ct) }));
        group.MapPost("/{id:guid}/resolve", (Guid id, ManualPaymentResolutionInput input, HttpContext http,
            IManualPaymentResolution resolutions, CancellationToken ct) => resolutions.RequestAsync(
                Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!), id,
                http.Request.Headers["Idempotency-Key"].ToString(), input, ct)).RequireAuthorization("payments.resolve");
        group.MapGet("/resolutions", (string? status, int? page, IManualPaymentResolution resolutions, CancellationToken ct) =>
            resolutions.ListAsync(status, page ?? 1, ct)).RequireAuthorization("payments.resolve");
    }
}
