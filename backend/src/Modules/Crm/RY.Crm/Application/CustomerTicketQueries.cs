using RY.Crm.Domain;
using RY.Customers.Contracts;

namespace RY.Crm.Application;

// For a future Customer-policy caller. The application takes the authenticated identity, never a customer ID.
internal sealed class CustomerTicketQueries(ITicketStore store, ICustomerCreditLookup owners)
{
    internal async Task<TicketPage<CustomerTicketItem>> ListAsync(Guid identityId, int? page, int? pageSize, CancellationToken ct)
    {
        var paging = TicketPaging.From(page, pageSize);
        var customer = await OwnerAsync(identityId, ct);
        return paging.Project(await store.ListOwnedAsync(customer, paging, ct), Project);
    }

    internal async Task<CustomerTicketItem> DetailAsync(Guid identityId, Guid id, CancellationToken ct)
    {
        var customer = await OwnerAsync(identityId, ct);
        return Project(await store.FindOwnedAsync(customer, id, ct) ?? throw TicketError.Missing());
    }

    internal async Task<TicketPage<CustomerTicketMessage>> MessagesAsync(Guid identityId, Guid id, int? page, int? pageSize, CancellationToken ct)
    {
        var paging = TicketPaging.From(page, pageSize);
        var customer = await OwnerAsync(identityId, ct);
        if (await store.FindOwnedAsync(customer, id, ct) is null) throw TicketError.Missing();
        return paging.Project(await store.PublicMessagesOwnedAsync(customer, id, paging, ct), row =>
            new CustomerTicketMessage(row.Id, row.AuthorKind == TicketAuthorKind.Customer ? "Customer" : "Support", row.Body, row.CreatedAt));
    }

    private async Task<Guid> OwnerAsync(Guid identityId, CancellationToken ct)
    {
        var owner = identityId == Guid.Empty ? null : await owners.GetForIdentityAsync(identityId, ct);
        return owner is not null && owner.CustomerId != Guid.Empty ? owner.CustomerId : throw TicketError.Missing();
    }

    private static CustomerTicketItem Project(Ticket row) => new(row.Id, row.Reference, row.Status switch
    {
        TicketStatus.New or TicketStatus.Open => "Open",
        TicketStatus.InProgress or TicketStatus.WaitingForInternal => "InProgress",
        TicketStatus.WaitingForCustomer => "WaitingForCustomer",
        TicketStatus.Resolved => "Resolved",
        TicketStatus.Closed => "Closed",
        TicketStatus.Cancelled => "Cancelled",
        _ => throw new InvalidOperationException("CRM ticket has no public status mapping.")
    }, row.CreatedAt, row.LastPublicActivityAt);
}

internal sealed record CustomerTicketItem(Guid Id, string Reference, string Status, DateTimeOffset CreatedAt, DateTimeOffset LastPublicActivityAt);
internal sealed record CustomerTicketMessage(Guid Id, string SenderKind, string Body, DateTimeOffset CreatedAt);
