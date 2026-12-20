using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Audit.Application;
using RY.Audit.Domain;

namespace RY.Audit.Presentation;

internal sealed record AuditItem(Guid Id, DateTimeOffset OccurredAt, string ActorType, Guid? ActorId,
    string Module, string Action, string TargetType, Guid TargetId, string Outcome, string? ReasonCode,
    Guid CorrelationId, string? TraceId, AuditMetadata? SanitizedMetadata)
{
    internal static AuditItem From(AuditEvent e, bool sensitive) => new(e.Id, e.OccurredAt, e.ActorType,
        e.ActorId, e.Module, e.Action, e.TargetType, e.TargetId, e.Outcome, e.ReasonCode, e.CorrelationId,
        sensitive ? e.TraceId : null, sensitive ? new AuditMetadata(e.RequestMethod) : null);
}

internal sealed record AuditMetadata(string? RequestMethod);
internal sealed record AuditPage(AuditItem[] Items, int Total, int Page, int PageSize);

internal static class AuditEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/audit-events").RequireAuthorization("Admin", "audit.read").WithTags("Audit");
        group.MapGet("", SearchAsync).Produces<AuditPage>().ProducesValidationProblem();
        group.MapGet("/{eventId:guid}", DetailAsync).Produces<AuditItem>().ProducesProblem(404);
    }

    private static async Task<IResult> SearchAsync([AsParameters] AuditQuery query,
        AuditQueryValidator validator, IAuditStore store, CancellationToken ct)
    {
        var validation = validator.Validate(query);
        if (!validation.IsValid)
            return Results.ValidationProblem(validation.ToDictionary(),
                extensions: new Dictionary<string, object?> { ["code"] = "audit.invalid_query" });
        var (items, total) = await store.SearchAsync(query, ct);
        return Results.Ok(new AuditPage(items.Select(e => AuditItem.From(e, false)).ToArray(), total, query.Page, query.PageSize));
    }

    private static async Task<IResult> DetailAsync(Guid eventId, IAuditStore store,
        IAuthorizationService authorization, ClaimsPrincipal user, CancellationToken ct)
    {
        var entry = await store.FindAsync(eventId, ct);
        if (entry is null)
            return Results.Problem(statusCode: 404, extensions: new Dictionary<string, object?> { ["code"] = "audit.not_found" });
        var sensitive = await authorization.AuthorizeAsync(user, "audit.read_sensitive");
        return Results.Ok(AuditItem.From(entry, sensitive.Succeeded));
    }
}
