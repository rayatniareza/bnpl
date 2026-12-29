using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Crm.Application;

namespace RY.Crm.Presentation;

internal static class TicketEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/v1/admin/crm").WithTags("CRM Tickets").RequireAuthorization("Admin");
        var tickets = admin.MapGroup("/tickets").RequireAuthorization("crm.tickets.read");
        admin.MapGet("/dashboard", (TicketQueries queries, ClaimsPrincipal user, CancellationToken ct) =>
            Read(() => queries.DashboardAsync(Actor(user), ct))).RequireAuthorization("crm.tickets.read");
        tickets.MapPost("/customer-lookup", (TicketQueries queries, ClaimsPrincipal user, TicketCustomerLookupRequest request, CancellationToken ct) =>
            Read(() => queries.CustomerLookupAsync(Actor(user), request, ct))).RequireAuthorization("crm.tickets.create");
        tickets.MapGet("/{id:guid}/assignee-options", (Guid id, TicketQueries queries, ClaimsPrincipal user, CancellationToken ct) =>
            Read(() => queries.AssigneeOptionsAsync(Actor(user), id, ct))).RequireAuthorization("crm.tickets.assign");
        tickets.MapGet("", (TicketQueries queries, ClaimsPrincipal user, [AsParameters] TicketSearch query, CancellationToken ct) =>
            Read(() => queries.ListAsync(Actor(user), query, ct)));
        tickets.MapPost("", (TicketCommands commands, HttpContext http, CreateTicketRequest request, CancellationToken ct) =>
            Write(http, key => commands.CreateAsync(Actor(http.User), key, request, ct)));
        tickets.MapGet("/{id:guid}", (Guid id, TicketQueries queries, ClaimsPrincipal user, CancellationToken ct) =>
            Read(() => queries.DetailAsync(Actor(user), id, ct)));
        tickets.MapPost("/{id:guid}/assignment", (Guid id, TicketCommands commands, HttpContext http, AssignTicketRequest request, CancellationToken ct) =>
            Write(http, key => commands.AssignAsync(Actor(http.User), id, key, request, ct)));
        tickets.MapPost("/{id:guid}/transitions", (Guid id, TicketCommands commands, HttpContext http, TransitionTicketRequest request, CancellationToken ct) =>
            Write(http, key => commands.TransitionAsync(Actor(http.User), id, key, request, ct)));
        tickets.MapPut("/{id:guid}/classification", (Guid id, TicketCommands commands, HttpContext http, ClassifyTicketRequest request, CancellationToken ct) =>
            Write(http, key => commands.ClassifyAsync(Actor(http.User), id, key, request, ct)));
        tickets.MapGet("/{id:guid}/history", (Guid id, TicketQueries queries, ClaimsPrincipal user, string? kind, int? page, int? pageSize, CancellationToken ct) =>
            Read(() => queries.HistoryAsync(Actor(user), id, kind, page, pageSize, ct))).RequireAuthorization("crm.tickets.history");

        foreach (var internalNote in new[] { false, true })
        {
            var segment = internalNote ? "internal-notes" : "messages";
            var read = tickets.MapGet($"/{{id:guid}}/{segment}", (Guid id, TicketQueries queries, ClaimsPrincipal user,
                int? page, int? pageSize, CancellationToken ct) =>
                Read(() => queries.MessagesAsync(Actor(user), id, internalNote, page, pageSize, ct)));
            if (internalNote) read.RequireAuthorization("crm.tickets.internal_read");
            tickets.MapPost($"/{{id:guid}}/{segment}", (Guid id, TicketCommands commands, HttpContext http, TicketBodyRequest request, CancellationToken ct) =>
                Write(http, key => commands.MessageAsync(Actor(http.User), id, key, request, internalNote, ct)))
                .RequireAuthorization(internalNote ? "crm.tickets.internal_write" : "crm.tickets.reply");
        }

        var categories = admin.MapGroup("/categories");
        categories.MapGet("", (TicketQueries queries, ClaimsPrincipal user, bool? includeInactive, CancellationToken ct) =>
            Read(() => queries.CategoriesAsync(Actor(user), includeInactive == true, ct)));
        categories.MapPost("", (TicketCommands commands, HttpContext http, CreateTicketCategoryRequest request, CancellationToken ct) =>
            Write(http, key => commands.CreateCategoryAsync(Actor(http.User), key, request, ct))).RequireAuthorization("crm.categories.manage");
        categories.MapPut("/{code}", (string code, TicketCommands commands, HttpContext http, UpdateTicketCategoryRequest request, CancellationToken ct) =>
            Write(http, key => commands.UpdateCategoryAsync(Actor(http.User), code, key, request, ct))).RequireAuthorization("crm.categories.manage");

        admin.MapGet("/customers/{id:guid}/sections/tickets", (Guid id, TicketQueries queries, ClaimsPrincipal user, CancellationToken ct) =>
            Read(() => queries.SummaryAsync(Actor(user), id, ct))).RequireAuthorization("customers.read", "crm.customers.read", "crm.tickets.read");
    }

    private static TicketActor Actor(ClaimsPrincipal user) => new(
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        user.FindAll("permission").Select(claim => claim.Value).ToHashSet(StringComparer.Ordinal));

    private static async Task<IResult> Read<T>(Func<Task<T>> action)
    {
        try { return Results.Ok(await action()); }
        catch (TicketError error) { return Problem(error.Status, error.Code); }
    }

    private static Task<IResult> Write<T>(HttpContext http, Func<Guid, Task<T>> action) =>
        http.Request.Headers["Idempotency-Key"] is { Count: 1 } values &&
        Guid.TryParseExact(values[0], "D", out var key) && key != Guid.Empty
            ? Read(() => action(key)) : Task.FromResult(Problem(400, "crm.invalid_operation_key"));

    private static IResult Problem(int status, string code) => Results.Problem(statusCode: status,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
