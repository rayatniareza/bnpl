using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Crm.Application;

namespace RY.Crm.Presentation;

internal static class CustomerSupportEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var support = endpoints.MapGroup("/api/v1/customers/me/support").WithTags("Customer Support").RequireAuthorization("Customer");
        support.MapGet("/categories", (CustomerConversations app, ClaimsPrincipal user, CancellationToken ct) =>
            Read(() => app.CategoriesAsync(Actor(user), ct)));
        var conversations = support.MapGroup("/conversations");
        conversations.MapGet("", (CustomerConversations app, ClaimsPrincipal user, int? page, int? pageSize, CancellationToken ct) =>
            Read(() => app.ListAsync(Actor(user), page, pageSize, ct)));
        conversations.MapPost("", (CustomerConversations app, HttpContext http, CustomerConversationStart request, CancellationToken ct) =>
            Write(http, key => app.StartAsync(Actor(http.User), key, request, ct)));
        conversations.MapGet("/{id:guid}", (CustomerConversations app, ClaimsPrincipal user, Guid id, CancellationToken ct) =>
            Read(() => app.DetailAsync(Actor(user), id, ct)));
        conversations.MapGet("/{id:guid}/messages", (CustomerConversations app, ClaimsPrincipal user, Guid id, string? before, int? pageSize, CancellationToken ct) =>
            Read(() => app.MessagesAsync(Actor(user), id, before, pageSize, ct)));
        conversations.MapPost("/{id:guid}/messages", (CustomerConversations app, HttpContext http, Guid id, CustomerConversationReply request, CancellationToken ct) =>
            Write(http, key => app.ReplyAsync(Actor(http.User), id, key, request, ct)));
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private static async Task<IResult> Read<T>(Func<Task<T>> execute)
    {
        try { return Results.Ok(await execute()); }
        catch (TicketError error) { return Problem(error.Status, error.Code); }
    }
    private static Task<IResult> Write<T>(HttpContext http, Func<Guid, Task<T>> execute) =>
        http.Request.Headers["Idempotency-Key"] is { Count: 1 } values && Guid.TryParseExact(values[0], "D", out var key) && key != Guid.Empty
            ? Read(() => execute(key)) : Task.FromResult(Problem(400, "crm.invalid_operation_key"));
    private static IResult Problem(int status, string code) => Results.Problem(statusCode: status,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
