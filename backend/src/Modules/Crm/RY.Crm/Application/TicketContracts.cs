using System.Text.Json.Serialization;
using RY.Crm.Domain;

namespace RY.Crm.Application;

internal sealed record TicketActor(Guid Id, IReadOnlySet<string> Permissions)
{
    internal bool Has(string permission) => Id != Guid.Empty && Permissions.Contains(permission);

    internal void Require(string permission)
    {
        if (!Has(permission)) throw new TicketError("crm.access_denied", 403);
    }
}

internal static class TicketPermissions
{
    internal const string Read = "crm.tickets.read", Create = "crm.tickets.create", Manage = "crm.tickets.manage",
        Reply = "crm.tickets.reply", Resolve = "crm.tickets.resolve", Close = "crm.tickets.close",
        AssignSelf = "crm.tickets.assign_self", Assign = "crm.tickets.assign", Supervise = "crm.tickets.supervise",
        InternalRead = "crm.tickets.internal_read", InternalWrite = "crm.tickets.internal_write",
        Category = "crm.tickets.category", Priority = "crm.tickets.priority", History = "crm.tickets.history",
        CategoryManage = "crm.categories.manage";
}

internal sealed class TicketError(string code, int status) : Exception(code)
{
    internal string Code { get; } = code;
    internal int Status { get; } = status;
    internal static TicketError Invalid() => new("crm.invalid_ticket_request", 400);
    internal static TicketError Missing() => new("crm.ticket_not_found", 404);
    internal static TicketError Stale() => new("crm.ticket_version_conflict", 409);
}

internal interface IEligibleTicketOperator
{
    Task<bool> CanReceiveAsync(Guid actor, Guid customerId, CancellationToken ct);
    Task<Guid[]> OptionsAsync(Guid customerId, CancellationToken ct);
}

internal sealed record CreateTicketRequest(Guid CustomerId, string? Subject, string? CategoryCode, string? Body, string? Reason = null,
    string? Priority = null);
internal sealed record TicketCustomerLookupRequest(string? CustomerId);
internal sealed record TicketBodyRequest(string? Body, int Version);
internal sealed record AssignTicketRequest(string? Operation, Guid? AssigneeId, string? Reason, int Version);
internal sealed record TransitionTicketRequest(string? Action, string? Reason, string? Body, string? ResolutionCode, int Version);
internal sealed record ClassifyTicketRequest(string? CategoryCode, string? Priority, int Version);
internal sealed record CreateTicketCategoryRequest(string? Code, string? Label, int SortOrder = 0);
internal sealed record UpdateTicketCategoryRequest(string? Label, bool IsActive, int SortOrder, int Version);
internal sealed record TicketSearch(Guid? CustomerId = null, string? Reference = null, string? Status = null, string? Priority = null,
    string? Category = null, Guid? AssigneeId = null, string? Assignment = null, bool? Mine = null,
    DateTimeOffset? CreatedFrom = null, DateTimeOffset? CreatedTo = null, DateTimeOffset? ActivityFrom = null,
    DateTimeOffset? ActivityTo = null, int? Page = null, int? PageSize = null);

internal sealed record TicketWriteReceipt(Guid Id, string Reference, int Version);
internal sealed record TicketPage<T>(T[] Items, int Page, int PageSize, bool HasMore);
internal sealed record TicketItem(Guid Id, string Reference, Guid CustomerId, string Subject, string CategoryCode,
    string Status, string Priority, Guid? AssigneeId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version,
    string Source, DateTimeOffset? ResolvedAt, DateTimeOffset? ClosedAt, string? ResolutionCode);
internal sealed record TicketMessageItem(Guid Id, string Body, Guid ActorId, DateTimeOffset CreatedAt, string AuthorKind);
internal sealed record TicketHistoryItem(string Kind, Guid ActorId, DateTimeOffset CreatedAt, int Version,
    string? FromStatus, string? ToStatus, Guid? FromAssigneeId, Guid? ToAssigneeId, string? Reason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FromCategoryCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToCategoryCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FromPriority = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToPriority = null);
internal sealed record TicketDashboard(Dictionary<string, int> Counts, int Mine, int Unassigned, TicketItem[] Recent);
internal sealed record TicketStatusCount(TicketStatus Status, int Count, int Mine, int Unassigned);
internal sealed record TicketAssigneeOption(Guid Id, string Label);
internal sealed record TicketCategoryItem(Guid Id, string Code, string Label, bool IsActive, int SortOrder, int Version);
internal sealed record TicketSummaryItem(Guid Id, string Reference, string Subject, string Status, string Priority,
    string CategoryLabel, DateTimeOffset UpdatedAt);
internal sealed record TicketSummary(TicketSummaryItem[] Items);
internal sealed record RecentTicket(Ticket Ticket, string CategoryLabel);

// Only built after the applicable application permission check. A supervisor still has a finite owner scope.
internal sealed record TicketVisibility(Guid[] Customers, Guid Actor, bool Supervised)
{
    internal static TicketVisibility For(TicketActor actor, ICustomerAccessScope scope) =>
        new(scope.ForOperator(actor.Id), actor.Id, actor.Has(TicketPermissions.Supervise));
}

internal sealed record TicketFilter(Guid? CustomerId, long? Reference, TicketStatus? Status, TicketPriority? Priority,
    string? Category, Guid? AssigneeId, string? Assignment, bool Mine, DateTimeOffset? CreatedFrom, DateTimeOffset? CreatedTo,
    DateTimeOffset? ActivityFrom, DateTimeOffset? ActivityTo);

internal readonly record struct TicketPaging(int Page, int Size)
{
    internal static TicketPaging From(int? page, int? size)
    {
        var result = new TicketPaging(page ?? 1, size ?? 20);
        if (result.Page is < 1 or > 1000 || result.Size is < 1 or > 50) throw TicketError.Invalid();
        return result;
    }

    internal int Skip => (Page - 1) * Size;
    internal TicketPage<T> Project<TSource, T>(TSource[] rows, Func<TSource, T> project) =>
        new(rows.Take(Size).Select(project).ToArray(), Page, Size, rows.Length > Size && Page < 1000);
}

internal interface ITicketStore
{
    Task LockWriteAsync(Guid actor, Guid key, CancellationToken ct);
    Task LockTicketAsync(Guid id, CancellationToken ct);
    Task LockCategoryAsync(string code, CancellationToken ct);
    Task<TicketOperationReceipt?> ReceiptAsync(Guid actor, Guid key, CancellationToken ct);
    Task<Ticket?> FindAsync(TicketVisibility visibility, Guid id, bool track, CancellationToken ct);
    Task<Ticket[]> ListAsync(TicketVisibility visibility, TicketFilter filter, TicketPaging page, CancellationToken ct);
    Task<TicketStatusCount[]> StatusCountsAsync(TicketVisibility visibility, CancellationToken ct);
    Task<RecentTicket[]> RecentAsync(TicketVisibility visibility, Guid customerId, CancellationToken ct);
    Task<TicketMessage[]> MessagesAsync(TicketVisibility visibility, Guid id, bool internalNote, TicketPaging page, CancellationToken ct);
    Task<TicketHistory[]> HistoryAsync(TicketVisibility visibility, Guid id, TicketHistoryKind? kind, TicketPaging page, CancellationToken ct);
    Task<TicketCategory?> CategoryAsync(string code, bool track, CancellationToken ct);
    Task<TicketCategory[]> CategoriesAsync(bool includeInactive, CancellationToken ct);
    Task<Ticket?> FindOwnedAsync(Guid customerId, Guid id, CancellationToken ct);
    Task<Ticket[]> ListOwnedAsync(Guid customerId, TicketPaging page, CancellationToken ct);
    Task<TicketMessage[]> PublicMessagesOwnedAsync(Guid customerId, Guid id, TicketPaging page, CancellationToken ct);
    void Add(Ticket ticket);
    void Add(TicketCategory category);
    void Add(TicketOperationReceipt receipt);
    Task SaveAsync(CancellationToken ct);
}
