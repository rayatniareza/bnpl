using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Collections.Application;

namespace RY.Collections.Presentation;

internal static class CollectionEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/collections/cases").RequireAuthorization("Admin", "collections.read").WithTags("Development collections");
        group.MapGet("", async (int? page, ICollectionDesk desk, CancellationToken ct) => page is < 1 or > 100000
            ? Results.Problem(statusCode: 400, title: "Invalid page") : Results.Ok(await desk.List(page ?? 1, ct)));
        group.MapGet("/{installment:guid}/history", (Guid installment, ICollectionDesk desk, CancellationToken ct) => desk.History(installment, ct));
        group.MapPost("/{installment:guid}/review", async (Guid installment, CaseUpdate update, ClaimsPrincipal user, ICollectionDesk desk, CancellationToken ct) =>
            await desk.Update(installment, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), update, ct)
                ? Results.NoContent() : Results.Problem(statusCode: 409, title: "Case cannot be updated"))
            .RequireAuthorization("collections.manage");
    }
}
