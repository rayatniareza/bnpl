using System.Text.Json;
using RY.Audit.Contracts;
using RY.Crm.Domain;
using RY.Customers.Contracts;

namespace RY.Crm.Application;

internal sealed class TicketQueries(ITicketStore store, ICustomerAccessScope scope, ICustomerSupportLookup customers,
    IAuditWriter audit, IEligibleTicketOperator eligibility)
{
    internal async Task<TicketDashboard> DashboardAsync(TicketActor actor, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        var visibility = TicketVisibility.For(actor, scope);
        var counts = Enum.GetNames<TicketStatus>().ToDictionary(status => status, _ => 0, StringComparer.Ordinal);
        if (visibility.Customers.Length == 0) return new(counts, 0, 0, []);

        var rows = await store.StatusCountsAsync(visibility, ct);
        foreach (var row in rows) counts[row.Status.ToString()] = row.Count;
        var (filter, page) = TicketQueryInput.Normalize(new(PageSize: 10));
        var recent = page.Project(await store.ListAsync(visibility, filter, page, ct), Project).Items;
        return new(counts, rows.Sum(row => row.Mine), rows.Sum(row => row.Unassigned), recent);
    }

    internal async Task<VerifiedCustomerSupportItem> CustomerLookupAsync(TicketActor actor, TicketCustomerLookupRequest input, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        actor.Require(TicketPermissions.Create);
        if (input.CustomerId?.Length != 36 || !Guid.TryParseExact(input.CustomerId, "D", out var id) || id == Guid.Empty)
            throw TicketError.Invalid();
        var customer = scope.ForOperator(actor.Id).Contains(id) ? await customers.FindVerifiedAsync(id, ct) : null;
        if (customer?.Id != id) throw new TicketError("crm.customer_not_found", 404);
        await audit.WriteAsync("Crm", "TicketCustomerLookup", "Customer", id, "Succeeded", null, actor.Id, ct);
        return customer;
    }

    internal async Task<TicketAssigneeOption[]> AssigneeOptionsAsync(TicketActor actor, Guid id, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        actor.Require(TicketPermissions.Assign);
        var ticket = await FindAsync(TicketVisibility.For(actor, scope), id, ct);
        return (await eligibility.OptionsAsync(ticket.CustomerId, ct)).Select(id => new TicketAssigneeOption(id, id.ToString("D"))).ToArray();
    }

    internal async Task<TicketPage<TicketItem>> ListAsync(TicketActor actor, TicketSearch input, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        var (filter, page) = TicketQueryInput.Normalize(input);
        var visibility = TicketVisibility.For(actor, scope);
        return page.Project(await store.ListAsync(visibility, filter, page, ct), Project);
    }

    internal async Task<TicketItem> DetailAsync(TicketActor actor, Guid id, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        var visibility = TicketVisibility.For(actor, scope);
        return Project(await FindAsync(visibility, id, ct));
    }

    internal async Task<TicketPage<TicketMessageItem>> MessagesAsync(TicketActor actor, Guid id, bool internalNote,
        int? page, int? pageSize, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        if (internalNote) actor.Require(TicketPermissions.InternalRead);
        var paging = TicketPaging.From(page, pageSize);
        var visibility = TicketVisibility.For(actor, scope);
        await FindAsync(visibility, id, ct);
        var rows = await store.MessagesAsync(visibility, id, internalNote, paging, ct);
        if (internalNote) await audit.WriteAsync("Crm", "TicketInternalNotesRead", "Ticket", id, "Succeeded", null, actor.Id, ct);
        return paging.Project(rows, row => new TicketMessageItem(row.Id, row.Body, row.ActorId, row.CreatedAt, row.AuthorKind.ToString()));
    }

    internal async Task<TicketPage<TicketHistoryItem>> HistoryAsync(TicketActor actor, Guid id, string? kind,
        int? page, int? pageSize, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        actor.Require(TicketPermissions.History);
        var selected = kind switch
        {
            null => (TicketHistoryKind?)null,
            "status" => TicketHistoryKind.Status,
            "assignment" => TicketHistoryKind.Assignment,
            "classification" => TicketHistoryKind.Classification,
            _ => throw TicketError.Invalid()
        };
        var paging = TicketPaging.From(page, pageSize);
        var visibility = TicketVisibility.For(actor, scope);
        await FindAsync(visibility, id, ct);
        var rows = await store.HistoryAsync(visibility, id, selected, paging, ct);
        await audit.WriteAsync("Crm", "TicketHistoryRead", "Ticket", id, "Succeeded", null, actor.Id, ct);
        return paging.Project(rows, row => row.Kind == TicketHistoryKind.Classification
            ? new TicketHistoryItem("classification", row.ActorId, row.CreatedAt, row.Version, null, null, null, null, null,
                row.FromCategoryCode, row.ToCategoryCode, row.FromPriority?.ToString(), row.ToPriority?.ToString())
            : new TicketHistoryItem(row.Kind == TicketHistoryKind.Assignment ? "assignment" : "status",
                row.ActorId, row.CreatedAt, row.Version, row.FromStatus?.ToString(), row.ToStatus?.ToString(),
                row.FromAssigneeId, row.ToAssigneeId, row.Reason));
    }

    internal async Task<TicketCategoryItem[]> CategoriesAsync(TicketActor actor, bool includeInactive, CancellationToken ct)
    {
        if (includeInactive || !actor.Has(TicketPermissions.Read)) actor.Require(TicketPermissions.CategoryManage);
        return (await store.CategoriesAsync(includeInactive, ct)).Select(row =>
            new TicketCategoryItem(row.Id, row.Code, row.Label, row.IsActive, row.SortOrder, row.Version)).ToArray();
    }

    internal async Task<TicketSummary> SummaryAsync(TicketActor actor, Guid customerId, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        actor.Require("crm.customers.read");
        actor.Require("customers.read");
        var visibility = TicketVisibility.For(actor, scope);
        var scoped = customerId != Guid.Empty && visibility.Customers.Contains(customerId);
        if (!scoped || (await customers.FindAsync(customerId, ct))?.Id != customerId)
        {
            await audit.WriteAsync("Crm", "CustomerTickets", "Customer360", Guid.Empty, scoped ? "NotFound" : "Denied", null, actor.Id, ct);
            throw new TicketError("crm.customer_not_found", 404);
        }

        var rows = await store.RecentAsync(visibility, customerId, ct);
        await audit.WriteAsync("Crm", "CustomerTickets", "Customer", customerId, "Succeeded", null, actor.Id, ct);
        return new(rows.Select(row => new TicketSummaryItem(row.Ticket.Id, row.Ticket.Reference, row.Ticket.Subject,
            row.Ticket.Status.ToString(), row.Ticket.Priority.ToString(), row.CategoryLabel, row.Ticket.LastPublicActivityAt)).ToArray());
    }

    private async Task<Ticket> FindAsync(TicketVisibility visibility, Guid id, CancellationToken ct) =>
        await store.FindAsync(visibility, id, false, ct) ?? throw TicketError.Missing();

    private static TicketItem Project(Ticket row) => new(row.Id, row.Reference, row.CustomerId, row.Subject, row.CategoryCode,
        row.Status.ToString(), row.Priority.ToString(), row.AssigneeId, row.CreatedAt, row.UpdatedAt, row.Version,
        row.Source.ToString(), row.ResolvedAt, row.ClosedAt, row.ResolutionCode);
}

internal static class TicketQueryInput
{
    internal static (TicketFilter Filter, TicketPaging Page) Normalize(TicketSearch input)
    {
        if (input.CustomerId == Guid.Empty || input.AssigneeId == Guid.Empty || input.Assignment is not (null or "assigned" or "unassigned") ||
            (input.Assignment == "unassigned" && (input.AssigneeId.HasValue || input.Mine == true)) ||
            input.CreatedFrom > input.CreatedTo || input.ActivityFrom > input.ActivityTo) throw TicketError.Invalid();

        long? number = null;
        if (input.Reference is not null)
        {
            if (input.Reference.Length > 32 || !Ticket.TryParseReference(LookupIdentifier.Digits(input.Reference.Trim()), out var reference))
                throw TicketError.Invalid();
            number = reference;
        }
        return (new(input.CustomerId, number, ParseEnum<TicketStatus>(input.Status), ParseEnum<TicketPriority>(input.Priority),
                input.Category is null ? null : TicketCommands.CategoryCode(input.Category), input.AssigneeId, input.Assignment, input.Mine == true,
                input.CreatedFrom?.ToUniversalTime(), input.CreatedTo?.ToUniversalTime(), input.ActivityFrom?.ToUniversalTime(), input.ActivityTo?.ToUniversalTime()),
            TicketPaging.From(input.Page, input.PageSize));
    }

    internal static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum
    {
        if (value is null) return null;
        foreach (var name in Enum.GetNames<TEnum>())
        {
            if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(JsonNamingPolicy.SnakeCaseLower.ConvertName(name), value, StringComparison.Ordinal))
                return Enum.Parse<TEnum>(name);
        }
        throw TicketError.Invalid();
    }
}
