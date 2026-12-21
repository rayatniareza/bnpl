using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Customers.Contracts;

namespace RY.Credit.Presentation;

internal static class CapacityEndpoints
{
    internal sealed record FacilityCommand(string? Reason, string? IdempotencyKey, string? AmountRial);
    internal sealed record AdjustmentCommand(Guid FacilityId, string? Action, string? AmountRial, string? Reason, string? IdempotencyKey);
    internal sealed record ApprovalCommand(string? IdempotencyKey);

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/v1/admin/credit").WithTags("Credit").RequireAuthorization("Admin");
        admin.MapGet("/facilities", (ICapacityOperations service, Guid? customerId, string? status, int? page, int? pageSize, CancellationToken ct) =>
            service.Facilities(customerId, status, page ?? 1, pageSize ?? 20, ct)).RequireAuthorization("credit.facilities.read");
        admin.MapGet("/facilities/{id:guid}", (Guid id, ICapacityOperations service, CancellationToken ct) =>
            service.FacilityDetails(id, null, ct)).RequireAuthorization("credit.facilities.read");
        admin.MapGet("/facilities/{id:guid}/movements", (Guid id, ICapacityOperations service, int? page, int? pageSize, CancellationToken ct) =>
            service.Movements(id, null, page ?? 1, pageSize ?? 20, ct)).RequireAuthorization("credit.facilities.read");
        foreach (var action in new[] { "freeze", "unfreeze", "suspend", "reactivate", "expire", "close", "block", "unblock" })
            admin.MapPost($"/facilities/{{id:guid}}/{action}", (Guid id, FacilityCommand input, ClaimsPrincipal user, ICapacityOperations service, CancellationToken ct) =>
                service.Transition(id, action, input.AmountRial, input.Reason, input.IdempotencyKey, Actor(user), ct))
                .RequireAuthorization(action is "block" or "unblock" ? "credit.facilities.adjust" : "credit.facilities.freeze");
        admin.MapGet("/adjustments", (ICapacityOperations service, Guid? facilityId, int? page, int? pageSize, CancellationToken ct) =>
            service.Adjustments(facilityId, page ?? 1, pageSize ?? 20, ct)).RequireAuthorization("credit.facilities.read");
        admin.MapPost("/adjustments", (AdjustmentCommand input, ClaimsPrincipal user, ICapacityOperations service, CancellationToken ct) =>
            service.RequestAdjustment(input.FacilityId, input.Action, input.AmountRial, input.Reason, input.IdempotencyKey, Actor(user), ct))
            .RequireAuthorization("credit.facilities.adjust");
        admin.MapPost("/adjustments/{id:guid}/approve", (Guid id, ApprovalCommand input, ClaimsPrincipal user, ICapacityOperations service, CancellationToken ct) =>
            service.ApproveAdjustment(id, input.IdempotencyKey, Actor(user), ct)).RequireAuthorization("credit.adjustments.approve");
        admin.MapGet("/reservations", (ICapacityOperations service, Guid? facilityId, Guid? customerId, string? status, int? page, int? pageSize, CancellationToken ct) =>
            service.Reservations(facilityId, customerId, status, page ?? 1, pageSize ?? 20, ct)).RequireAuthorization("credit.reservations.read");
        admin.MapGet("/reservations/{id:guid}", (Guid id, ICapacityOperations service, CancellationToken ct) =>
            service.ReservationDetails(id, ct)).RequireAuthorization("credit.reservations.read");
        admin.MapGet("/exposure", (string scope, Guid scopeId, ICreditExposureQuery service, CancellationToken ct) =>
            service.GetExposureAsync(scope, scopeId, ct)).RequireAuthorization("credit.exposure.read");
        admin.MapPost("/integrity", (Guid? facilityId, ICreditIntegrityService service, CancellationToken ct) =>
            service.VerifyAsync(facilityId, ct)).RequireAuthorization("credit.integrity.execute");

        var customer = endpoints.MapGroup("/api/v1/customers/me/credit").WithTags("Credit").RequireAuthorization("Customer");
        customer.MapGet("/facilities", async (ClaimsPrincipal user, ICustomerCreditLookup identity, ICapacityOperations service, int? page, int? pageSize, CancellationToken ct) =>
            await service.Facilities(await Owner(user, identity, ct), null, page ?? 1, pageSize ?? 20, ct));
        customer.MapGet("/facilities/{id:guid}", async (Guid id, ClaimsPrincipal user, ICustomerCreditLookup identity, ICapacityOperations service, CancellationToken ct) =>
            await service.FacilityDetails(id, await Owner(user, identity, ct), ct));
        customer.MapGet("/summary", async (ClaimsPrincipal user, ICustomerCreditLookup identity, ICapacityOperations service, CancellationToken ct) =>
            await service.Summary(await Owner(user, identity, ct), ct));
        customer.MapGet("/movements", async (ClaimsPrincipal user, ICustomerCreditLookup identity, ICapacityOperations service, Guid? facilityId, int? page, int? pageSize, CancellationToken ct) =>
            await service.Movements(facilityId, await Owner(user, identity, ct), page ?? 1, pageSize ?? 20, ct));
    }

    private static Guid Actor(ClaimsPrincipal caller) => Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
        ? id : throw new CreditOperationException("credit.access_denied", 403);

    private static async Task<Guid> Owner(ClaimsPrincipal caller, ICustomerCreditLookup identity, CancellationToken ct) =>
        (await identity.GetForIdentityAsync(Actor(caller), ct))?.CustomerId ?? throw new CreditOperationException("credit.not_found", 404);
}
