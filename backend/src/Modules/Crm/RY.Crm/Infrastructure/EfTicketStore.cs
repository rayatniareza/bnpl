using Microsoft.EntityFrameworkCore;
using RY.Crm.Application;
using RY.Crm.Domain;

namespace RY.Crm.Infrastructure;

internal sealed class EfTicketStore(CrmDbContext db) : ITicketStore, ICustomerConversationStore
{
    // Distinct lock namespaces. All locks live only for the host transaction and precede reads that
    // settle replay, custody/version or category activation. Database keys/tokens remain the backstop.
    public Task LockWriteAsync(Guid actor, Guid key, CancellationToken ct) => LockAsync($"operation:{actor:N}:{key:N}", ct);
    public Task LockTicketAsync(Guid id, CancellationToken ct) => LockAsync($"ticket:{id:N}", ct);
    public Task LockCategoryAsync(string code, CancellationToken ct) => LockAsync("category:" + code, ct);

    private Task LockAsync(string key, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({"ry.crm:" + key}, 0))", ct);

    public Task<TicketOperationReceipt?> ReceiptAsync(Guid actor, Guid key, CancellationToken ct) =>
        db.TicketOperationReceipts.AsNoTracking().SingleOrDefaultAsync(row => row.ActorId == actor && row.OperationKey == key, ct);

    public Task<Ticket?> FindAsync(TicketVisibility visibility, Guid id, bool track, CancellationToken ct) =>
        Visible(visibility, track).SingleOrDefaultAsync(row => row.Id == id, ct);

    public Task<Ticket[]> ListAsync(TicketVisibility visibility, TicketFilter filter, TicketPaging page, CancellationToken ct)
    {
        var rows = Visible(visibility);
        if (filter.CustomerId is { } customer) rows = rows.Where(row => row.CustomerId == customer);
        if (filter.Reference is { } reference) rows = rows.Where(row => row.ReferenceNumber == reference);
        if (filter.Status is { } status) rows = rows.Where(row => row.Status == status);
        if (filter.Priority is { } priority) rows = rows.Where(row => row.Priority == priority);
        if (filter.Category is { } category) rows = rows.Where(row => row.CategoryCode == category);
        if (filter.AssigneeId is { } assignee) rows = rows.Where(row => row.AssigneeId == assignee);
        if (filter.Mine) rows = rows.Where(row => row.AssigneeId == visibility.Actor);
        if (filter.Assignment == "assigned") rows = rows.Where(row => row.AssigneeId != null);
        if (filter.Assignment == "unassigned") rows = rows.Where(row => row.AssigneeId == null);
        if (filter.CreatedFrom is { } createdFrom) rows = rows.Where(row => row.CreatedAt >= createdFrom);
        if (filter.CreatedTo is { } createdTo) rows = rows.Where(row => row.CreatedAt <= createdTo);
        if (filter.ActivityFrom is { } activityFrom) rows = rows.Where(row => row.UpdatedAt >= activityFrom);
        if (filter.ActivityTo is { } activityTo) rows = rows.Where(row => row.UpdatedAt <= activityTo);
        return rows.OrderByDescending(row => row.UpdatedAt).ThenByDescending(row => row.Id)
            .Skip(page.Skip).Take(page.Size + 1).ToArrayAsync(ct);
    }

    public Task<RecentTicket[]> RecentAsync(TicketVisibility visibility, Guid customerId, CancellationToken ct)
    {
        var recent = Visible(visibility).Where(row => row.CustomerId == customerId)
            .OrderByDescending(row => row.LastPublicActivityAt).ThenByDescending(row => row.Id).Take(5);
        return (from row in recent
                join category in db.TicketCategories.AsNoTracking() on row.CategoryCode equals category.Code
                orderby row.LastPublicActivityAt descending, row.Id descending
                select new RecentTicket(row, category.Label)).ToArrayAsync(ct);
    }

    public Task<TicketStatusCount[]> StatusCountsAsync(TicketVisibility visibility, CancellationToken ct) =>
        StatusCounts(visibility).ToArrayAsync(ct);

    internal IQueryable<TicketStatusCount> StatusCounts(TicketVisibility visibility) =>
        Visible(visibility).GroupBy(row => row.Status).Select(group => new TicketStatusCount(group.Key, group.Count(),
            group.Count(row => row.AssigneeId == visibility.Actor), group.Count(row => row.AssigneeId == null)));

    public Task<TicketMessage[]> MessagesAsync(TicketVisibility visibility, Guid id, bool internalNote, TicketPaging page,
        CancellationToken ct) => ReadMessagesAsync(Visible(visibility), id,
            internalNote ? TicketMessageAudience.Internal : TicketMessageAudience.Public, page, ct);

    public Task<TicketHistory[]> HistoryAsync(TicketVisibility visibility, Guid id, TicketHistoryKind? kind, TicketPaging page,
        CancellationToken ct)
    {
        var tickets = Visible(visibility);
        var rows = db.TicketHistories.AsNoTracking().Where(row => row.TicketId == id && tickets.Any(ticket => ticket.Id == row.TicketId));
        rows = kind switch
        {
            TicketHistoryKind.Status => rows.Where(row => row.Kind == TicketHistoryKind.Status || row.Kind == TicketHistoryKind.Created),
            TicketHistoryKind.Assignment => rows.Where(row => row.Kind == TicketHistoryKind.Assignment),
            TicketHistoryKind.Classification => rows.Where(row => row.Kind == TicketHistoryKind.Classification),
            _ => rows.Where(row => row.Kind == TicketHistoryKind.Status || row.Kind == TicketHistoryKind.Created || row.Kind == TicketHistoryKind.Assignment)
        };
        return rows.OrderByDescending(row => row.Version).Skip(page.Skip).Take(page.Size + 1).ToArrayAsync(ct);
    }

    public Task<TicketCategory?> CategoryAsync(string code, bool track, CancellationToken ct) =>
        (track ? db.TicketCategories : db.TicketCategories.AsNoTracking()).SingleOrDefaultAsync(row => row.Code == code, ct);

    public Task<TicketCategory[]> CategoriesAsync(bool includeInactive, CancellationToken ct) =>
        db.TicketCategories.AsNoTracking().Where(row => includeInactive || row.IsActive)
            .OrderBy(row => row.SortOrder).ThenBy(row => row.Code).ToArrayAsync(ct);

    public Task<Ticket?> FindOwnedAsync(Guid customerId, Guid id, CancellationToken ct) =>
        Owned(customerId).SingleOrDefaultAsync(row => row.Id == id, ct);

    public Task<Ticket[]> ListOwnedAsync(Guid customerId, TicketPaging page, CancellationToken ct) =>
        Owned(customerId).OrderByDescending(row => row.LastPublicActivityAt).ThenByDescending(row => row.Id)
            .Skip(page.Skip).Take(page.Size + 1).ToArrayAsync(ct);

    public Task<TicketMessage[]> PublicMessagesOwnedAsync(Guid customerId, Guid id, TicketPaging page, CancellationToken ct) =>
        ReadMessagesAsync(Owned(customerId), id, TicketMessageAudience.Public, page, ct);

    public Task<Ticket?> FindConversationAsync(Guid customer, Guid id, bool track, CancellationToken ct) =>
        (track ? db.Tickets : db.Tickets.AsNoTracking()).SingleOrDefaultAsync(row => row.CustomerId == customer && row.Id == id, ct);

    public Task<TicketMessage[]> PublicPageAsync(Guid customer, Guid id, int? beforeVersion, int limit, CancellationToken ct)
    {
        var rows = PublicConversation(customer, id);
        if (beforeVersion is { } before) rows = rows.Where(row => row.Version < before);
        return rows.OrderByDescending(row => row.Version).Take(limit).ToArrayAsync(ct);
    }

    public Task<TicketMessage?> PublicByIdAsync(Guid customer, Guid id, Guid messageId, CancellationToken ct) =>
        PublicConversation(customer, id).SingleOrDefaultAsync(row => row.Id == messageId, ct);

    public Task<TicketMessage?> PublicAtVersionAsync(Guid customer, Guid id, int version, CancellationToken ct) =>
        PublicConversation(customer, id).SingleOrDefaultAsync(row => row.Version == version, ct);

    private IQueryable<TicketMessage> PublicConversation(Guid customer, Guid id) => db.TicketMessages.AsNoTracking()
        .Where(row => row.TicketId == id && row.Audience == TicketMessageAudience.Public &&
            db.Tickets.Any(ticket => ticket.Id == id && ticket.CustomerId == customer));

    public void Add(Ticket ticket) => db.Tickets.Add(ticket);
    public void Add(TicketCategory category) => db.TicketCategories.Add(category);
    public void Add(TicketOperationReceipt receipt) => db.TicketOperationReceipts.Add(receipt);

    public async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw TicketError.Stale(); }
    }

    private IQueryable<Ticket> Visible(TicketVisibility visibility, bool track = false)
    {
        var rows = track ? db.Tickets : db.Tickets.AsNoTracking();
        if (visibility.Customers.Length == 0) return rows.Where(_ => false);
        rows = rows.Where(row => visibility.Customers.Contains(row.CustomerId));
        return visibility.Supervised ? rows : rows.Where(row => row.AssigneeId == visibility.Actor || row.AssigneeId == null);
    }

    private IQueryable<Ticket> Owned(Guid customerId) => db.Tickets.AsNoTracking().Where(row => row.CustomerId == customerId);

    private Task<TicketMessage[]> ReadMessagesAsync(IQueryable<Ticket> tickets, Guid id, TicketMessageAudience audience,
        TicketPaging page, CancellationToken ct) => db.TicketMessages.AsNoTracking()
        .Where(row => row.TicketId == id && row.Audience == audience && tickets.Any(ticket => ticket.Id == row.TicketId))
        .OrderBy(row => row.Version).Skip(page.Skip).Take(page.Size + 1).ToArrayAsync(ct);
}
