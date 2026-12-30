using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Transactions;
using RY.Audit.Contracts;
using RY.Crm.Domain;
using RY.Customers.Contracts;

namespace RY.Crm.Application;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CustomerConversationStart(string? Body, string? CategoryCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CustomerConversationReply(string? Body);
internal sealed record CustomerTopic(string Code, string Label);
internal sealed record CustomerConversation(Guid Id, string Reference, string Title, string Status, bool CanReply, DateTimeOffset UpdatedAt);
internal sealed record CustomerPublicMessage(Guid Id, string Sender, string Body, DateTimeOffset CreatedAt);
internal sealed record CustomerMessagePage(CustomerPublicMessage[] Items, bool HasMore, Guid? NextCursor);

internal interface ICustomerConversationStore
{
    Task<Ticket?> FindConversationAsync(Guid customer, Guid id, bool track, CancellationToken ct);
    Task<TicketMessage[]> PublicPageAsync(Guid customer, Guid id, int? beforeVersion, int limit, CancellationToken ct);
    Task<TicketMessage?> PublicByIdAsync(Guid customer, Guid id, Guid messageId, CancellationToken ct);
    Task<TicketMessage?> PublicAtVersionAsync(Guid customer, Guid id, int version, CancellationToken ct);
}

internal sealed class CustomerConversations(ITicketStore tickets, ICustomerConversationStore conversations,
    ICustomerCreditLookup customers, IAuditWriter audit, TimeProvider clock)
{
    private const string General = "other";
    private static readonly HashSet<string> Topics = new(StringComparer.Ordinal)
    { "account", "identity", "credit", "purchase", "repayment", "payment", "refund", "technical", General };

    internal async Task<CustomerTopic[]> CategoriesAsync(Guid identity, CancellationToken ct)
    {
        await OwnerAsync(identity, false, ct);
        return (await tickets.CategoriesAsync(false, ct)).Where(row => Topics.Contains(row.Code))
            .Select(row => new CustomerTopic(row.Code, row.Label)).ToArray();
    }

    internal async Task<TicketPage<CustomerConversation>> ListAsync(Guid identity, int? page, int? pageSize, CancellationToken ct)
    {
        var paging = TicketPaging.From(page, pageSize);
        var owner = await OwnerAsync(identity, false, ct);
        return paging.Project(await tickets.ListOwnedAsync(owner, paging, ct), Project);
    }

    internal async Task<CustomerConversation> DetailAsync(Guid identity, Guid id, CancellationToken ct) =>
        Project(await FindAsync(await OwnerAsync(identity, false, ct), id, false, ct));

    internal async Task<CustomerMessagePage> MessagesAsync(Guid identity, Guid id, string? before, int? pageSize, CancellationToken ct)
    {
        var size = TicketPaging.From(1, pageSize).Size;
        var owner = await OwnerAsync(identity, false, ct);
        await FindAsync(owner, id, false, ct);
        int? beforeVersion = null;
        if (before is not null)
        {
            if (!Guid.TryParseExact(before, "D", out var cursor) || cursor == Guid.Empty) throw TicketError.Invalid();
            beforeVersion = (await conversations.PublicByIdAsync(owner, id, cursor, ct) ?? throw TicketError.Missing()).Version;
        }
        var rows = await conversations.PublicPageAsync(owner, id, beforeVersion, size + 1, ct);
        return new(rows.Take(size).Reverse().Select(ProjectMessage).ToArray(), rows.Length > size,
            rows.Length > size ? rows[size - 1].Id : null);
    }

    internal async Task<CustomerConversation> StartAsync(Guid identity, Guid key, CustomerConversationStart request, CancellationToken ct)
    {
        const string command = "CustomerConversationStart";
        var code = request.CategoryCode is null ? General : TicketCommands.CategoryCode(request.CategoryCode);
        if (!Topics.Contains(code)) throw TicketError.Invalid();
        var body = Body(request.Body);
        var fingerprint = Fingerprint(new { CategoryCode = code, Body = body });
        await BeginAsync(identity, key, ct);
        var owner = await OwnerAsync(identity, true, ct);
        var receipt = await ReceiptAsync(identity, key, command, fingerprint, ct);
        if (receipt is not null) return Project(await FindAsync(owner, receipt.TicketId ?? Guid.Empty, false, ct));

        await tickets.LockCategoryAsync(code, ct);
        var category = await tickets.CategoryAsync(code, false, ct);
        if (category is null || !category.IsActive) throw new TicketError("crm.category_inactive", 409);
        var now = clock.GetUtcNow();
        var ticket = Ticket.Create(owner, category, $"پشتیبانی: {category.Label}", body, identity, now, source: TicketSource.CustomerApp);
        tickets.Add(ticket);
        await SaveAsync(identity, key, command, fingerprint, ticket, now, ct);
        return Project(ticket);
    }

    internal async Task<CustomerPublicMessage> ReplyAsync(Guid identity, Guid id, Guid key, CustomerConversationReply request, CancellationToken ct)
    {
        const string command = "CustomerConversationReply";
        var body = Body(request.Body);
        var fingerprint = Fingerprint(new { Id = id, Body = body });
        await BeginAsync(identity, key, ct);
        var owner = await OwnerAsync(identity, true, ct);
        // Check ownership before acquiring a ticket-wide lock, then read the current state under that lock.
        await FindAsync(owner, id, false, ct);
        await tickets.LockTicketAsync(id, ct);
        var ticket = await FindAsync(owner, id, true, ct);
        var receipt = await ReceiptAsync(identity, key, command, fingerprint, ct);
        if (receipt is not null)
            return ProjectMessage(await conversations.PublicAtVersionAsync(owner, id, receipt.ResultVersion, ct)
                ?? throw new InvalidOperationException("Missing CRM reply receipt outcome."));
        if (!ticket.IsActive) throw new TicketError("crm.conversation_read_only", 409);
        var now = clock.GetUtcNow();
        ticket.Reply(identity, body, now, isCustomer: true);
        await SaveAsync(identity, key, command, fingerprint, ticket, now, ct);
        return ProjectMessage(ticket.Messages.Single());
    }

    private async Task<Guid> OwnerAsync(Guid identity, bool lockCurrent, CancellationToken ct)
    {
        var owner = identity == Guid.Empty ? null : await customers.GetForIdentityAsync(identity, ct);
        if (owner is null || owner.CustomerId == Guid.Empty || !owner.HasApprovedVerification || owner.Status != "Active")
            throw new TicketError("crm.customer_not_verified", 403);
        if (lockCurrent)
        {
            var current = await customers.GetForCustomerAsync(owner.CustomerId, true, ct);
            if (current?.CustomerId != owner.CustomerId || !current.HasApprovedVerification || current.Status != "Active")
                throw new TicketError("crm.customer_not_verified", 403);
        }
        return owner.CustomerId;
    }

    private async Task<Ticket> FindAsync(Guid owner, Guid id, bool track, CancellationToken ct) =>
        await conversations.FindConversationAsync(owner, id, track, ct) ?? throw TicketError.Missing();

    private Task BeginAsync(Guid identity, Guid key, CancellationToken ct)
    {
        if (identity == Guid.Empty) throw TicketError.Missing();
        if (key == Guid.Empty) throw TicketError.Invalid();
        if (Transaction.Current is null) throw new InvalidOperationException("CRM writes require the host transaction.");
        return tickets.LockWriteAsync(identity, key, ct);
    }

    private async Task<TicketOperationReceipt?> ReceiptAsync(Guid identity, Guid key, string command, string fingerprint, CancellationToken ct)
    {
        var receipt = await tickets.ReceiptAsync(identity, key, ct);
        if (receipt is not null && (receipt.Command != command || receipt.PayloadFingerprint != fingerprint))
            throw new TicketError("crm.idempotency_conflict", 409);
        return receipt;
    }

    private async Task SaveAsync(Guid identity, Guid key, string command, string fingerprint, Ticket ticket, DateTimeOffset now, CancellationToken ct)
    {
        tickets.Add(new TicketOperationReceipt(identity, key, command, fingerprint, ticket.Id, ticket.Version, now));
        await tickets.SaveAsync(ct);
        await audit.WriteAsync("Crm", command, "Ticket", ticket.Id, "Succeeded", null, identity, ct);
    }

    private static string Body(string? body)
    {
        try { return TicketText.Body(body); }
        catch (TicketRuleException error) { throw new TicketError($"crm.{error.Code}", 400); }
    }

    private static string Fingerprint<T>(T payload) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));

    internal static CustomerConversation Project(Ticket row) => new(row.Id, row.Reference, "گفت‌وگو با پشتیبانی", row.PublicState switch
    {
        ConversationState.Received => "received",
        ConversationState.InReview => "in_review",
        ConversationState.AwaitingYou => "awaiting_you",
        ConversationState.Answered => "answered",
        ConversationState.Ended => "ended",
        _ => throw new InvalidOperationException("CRM ticket has no public status mapping.")
    }, row.IsActive, row.LastPublicActivityAt);

    private static CustomerPublicMessage ProjectMessage(TicketMessage row) => new(row.Id,
        row.AuthorKind == TicketAuthorKind.Customer ? "Customer" : "Support", row.Body, row.CreatedAt);
}
