using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Settlement.Contracts;

namespace RY.Settlement.Presentation;

internal static class PayableEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/merchant/payables", (Guid merchantId, int? page, ClaimsPrincipal user, IMerchantPayables book, CancellationToken ct) =>
            book.ListAsync(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), merchantId, page ?? 1, ct)).RequireAuthorization("Merchant").WithTags("Settlement");
        app.MapGet("/api/v1/admin/payables", (Guid? merchantId, int? page, IMerchantPayables book, CancellationToken ct) =>
            book.ListAsync(null, merchantId, page ?? 1, ct)).RequireAuthorization("Admin", "settlement.read").WithTags("Settlement");
    }
}
