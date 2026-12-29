using System.Security.Cryptography;
using System.Text.Json;
using System.Transactions;
using RY.Audit.Contracts;
using RY.Crm.Domain;
using RY.Customers.Contracts;

namespace RY.Crm.Application;

internal sealed class TicketCommands(ITicketStore store, ICustomerAccessScope scope, ICustomerCreditLookup customers,
    IEligibleTicketOperator eligibility, IAuditWriter audit, TimeProvider clock)
{
    internal async Task<TicketWriteReceipt> CreateAsync(TicketActor actor, Guid key, CreateTicketRequest input, CancellationToken ct)
    {
        Require(actor, TicketPermissions.Create);
        if (input.Priority is not null) actor.Require(TicketPermissions.Priority);
        var priority = TicketQueryInput.ParseEnum<TicketPriority>(input.Priority);
        if (input.CustomerId == Guid.Empty) throw TicketError.Invalid();
        var visibility = TicketVisibility.For(actor, scope);
        if (!visibility.Customers.Contains(input.CustomerId)) throw CustomerMissing();
        var code = CategoryCode(input.CategoryCode);
        var subject = Domain(() => TicketText.Subject(input.Subject));
        var body = Domain(() => TicketText.Body(input.Body));
        var reason = Reason(input.Reason);
        // Keep the original receipt fingerprint for clients that omit priority.
        var digest = priority is null
            ? Fingerprint(new { input.CustomerId, Subject = subject, CategoryCode = code, Body = body, Reason = reason })
            : Fingerprint(new { input.CustomerId, Subject = subject, CategoryCode = code, Body = body, Reason = reason, Priority = priority.Value });
        const string command = "TicketCreate";
        await BeginAsync(actor, key, ct);
        var receipt = await store.ReceiptAsync(actor.Id, key, ct);
        if (receipt is not null)
        {
            Match(receipt, command, digest);
            var original = await store.FindAsync(visibility, receipt.TicketId ?? Guid.Empty, false, ct) ?? throw TicketError.Missing();
            return new(original.Id, original.Reference, receipt.ResultVersion);
        }

        // Verify the exact owner record and keep that evidence current through the write transaction.
        var customer = await customers.GetForCustomerAsync(input.CustomerId, true, ct);
        if (customer?.CustomerId != input.CustomerId) throw CustomerMissing();
        if (!customer.HasApprovedVerification) throw new TicketError("crm.customer_not_verified", 409);
        var category = await ActiveCategoryAsync(code, ct);
        var now = clock.GetUtcNow();
        var ticket = Domain(() => Ticket.Create(input.CustomerId, category, subject, body, actor.Id, now, reason,
            priority ?? TicketPriority.Normal));
        store.Add(ticket);
        await SaveAsync(actor, key, command, digest, ticket.Id, ticket.Version, now, null, null, ct);
        return new(ticket.Id, ticket.Reference, ticket.Version);
    }

    internal Task<TicketWriteReceipt> MessageAsync(TicketActor actor, Guid id, Guid key, TicketBodyRequest input,
        bool internalNote, CancellationToken ct)
    {
        Require(actor, internalNote ? TicketPermissions.InternalWrite : TicketPermissions.Reply);
        var body = Domain(() => TicketText.Body(input.Body));
        return MutateAsync(actor, id, key, input.Version, internalNote ? "TicketInternalNote" : "TicketReply", new { Body = body },
            (ticket, now) =>
            {
                if (internalNote) ticket.AddInternalNote(actor.Id, body, now);
                else ticket.Reply(actor.Id, body, now);
                return Task.CompletedTask;
            }, ct);
    }

    internal Task<TicketWriteReceipt> AssignAsync(TicketActor actor, Guid id, Guid key, AssignTicketRequest input, CancellationToken ct)
    {
        var claim = input.Operation == "claim";
        Require(actor, claim ? TicketPermissions.AssignSelf : TicketPermissions.Assign);
        if (input.Operation is not ("claim" or "assign" or "unassign") ||
            (input.Operation == "assign" ? input.AssigneeId is null || input.AssigneeId == Guid.Empty : input.AssigneeId is not null) ||
            (claim ? input.Reason is not null : input.Reason is null)) throw TicketError.Invalid();

        var assignee = claim ? actor.Id : input.AssigneeId;
        var reason = Reason(input.Reason);
        var command = input.Operation switch { "claim" => "TicketClaim", "unassign" => "TicketUnassign", _ => "TicketAssignment" };
        return MutateAsync(actor, id, key, input.Version, command, new { input.Operation, AssigneeId = assignee, Reason = reason },
            async (ticket, now) =>
            {
                if (assignee is { } destination && !await eligibility.CanReceiveAsync(destination, ticket.CustomerId, ct))
                    throw new TicketError("crm.assignee_ineligible", 409);
                if (claim) ticket.Claim(actor.Id, now);
                else ticket.Assign(actor.Id, assignee, reason, now);
            }, ct);
    }

    internal Task<TicketWriteReceipt> TransitionAsync(TicketActor actor, Guid id, Guid key, TransitionTicketRequest input, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        var action = input.Action switch
        {
            "triage" => TicketTransition.Triage, "start" => TicketTransition.Start, "wait_customer" => TicketTransition.WaitCustomer,
            "wait_internal" => TicketTransition.WaitInternal, "resume" => TicketTransition.Resume, "resolve" => TicketTransition.Resolve,
            "close" => TicketTransition.Close, "cancel" => TicketTransition.Cancel, "return_to_open" => TicketTransition.ReturnToOpen,
            _ => throw TicketError.Invalid()
        };
        actor.Require(action switch
        {
            TicketTransition.Resolve => TicketPermissions.Resolve,
            TicketTransition.Close => TicketPermissions.Close,
            _ => TicketPermissions.Manage
        });
        var publicMessage = action is TicketTransition.WaitCustomer or TicketTransition.Resolve;
        if (publicMessage) actor.Require(TicketPermissions.Reply);
        if (action is TicketTransition.Cancel or TicketTransition.ReturnToOpen) actor.Require(TicketPermissions.Supervise);
        if ((!publicMessage && input.Body is not null) || (action != TicketTransition.Resolve && input.ResolutionCode is not null))
            throw TicketError.Invalid();
        var reason = Reason(input.Reason);
        var body = input.Body is null ? null : Domain(() => TicketText.Body(input.Body));
        var resolutionCode = input.ResolutionCode is null ? null : Domain(() => TicketText.ResolutionCode(input.ResolutionCode));
        var command = action switch { TicketTransition.Resolve => "TicketResolve", TicketTransition.Close => "TicketClose", _ => "TicketTransition" };
        return MutateAsync(actor, id, key, input.Version, command, new { Action = action, Reason = reason, Body = body, ResolutionCode = resolutionCode },
            (ticket, now) =>
            {
                if (action == TicketTransition.Start && ticket.AssigneeId != actor.Id && ticket.AssigneeId is not null)
                {
                    actor.Require(TicketPermissions.Supervise);
                    if (reason is null) throw TicketError.Invalid();
                }
                ticket.Transition(actor.Id, action, now, reason, body, resolutionCode);
                return Task.CompletedTask;
            }, ct);
    }

    internal Task<TicketWriteReceipt> ClassifyAsync(TicketActor actor, Guid id, Guid key, ClassifyTicketRequest input, CancellationToken ct)
    {
        actor.Require(TicketPermissions.Read);
        if (input.CategoryCode is not null) actor.Require(TicketPermissions.Category);
        if (input.Priority is not null) actor.Require(TicketPermissions.Priority);
        if (input.CategoryCode is null && input.Priority is null) throw TicketError.Invalid();
        var code = input.CategoryCode is null ? null : CategoryCode(input.CategoryCode);
        var priority = TicketQueryInput.ParseEnum<TicketPriority>(input.Priority);
        return MutateAsync(actor, id, key, input.Version, "TicketClassification", new { CategoryCode = code, Priority = priority },
            async (ticket, now) => ticket.Classify(actor.Id, code is null ? null : await ActiveCategoryAsync(code, ct), priority, now), ct);
    }

    internal Task<TicketWriteReceipt> CreateCategoryAsync(TicketActor actor, Guid key, CreateTicketCategoryRequest input, CancellationToken ct)
    {
        actor.Require(TicketPermissions.CategoryManage);
        var code = CategoryCode(input.Code);
        var label = Domain(() => TicketText.CategoryLabel(input.Label));
        return ChangeCategoryAsync(actor, key, code, "TicketCategoryCreate", new { Label = label, input.SortOrder }, category =>
        {
            if (category is not null) throw new TicketError("crm.category_exists", 409);
            var created = new TicketCategory(code, label, input.SortOrder);
            store.Add(created);
            return created;
        }, ct);
    }

    internal Task<TicketWriteReceipt> UpdateCategoryAsync(TicketActor actor, string code, Guid key, UpdateTicketCategoryRequest input, CancellationToken ct)
    {
        actor.Require(TicketPermissions.CategoryManage);
        Expected(input.Version);
        var label = Domain(() => TicketText.CategoryLabel(input.Label));
        return ChangeCategoryAsync(actor, key, CategoryCode(code), "TicketCategoryUpdate", new { Label = label, input.IsActive, input.SortOrder, input.Version }, category =>
        {
            if (category is null) throw CategoryMissing();
            if (category.Version != input.Version) throw TicketError.Stale();
            category.Update(label, input.IsActive, input.SortOrder);
            return category;
        }, ct);
    }

    private async Task<TicketWriteReceipt> MutateAsync<T>(TicketActor actor, Guid id, Guid key, int version, string command,
        T payload, Func<Ticket, DateTimeOffset, Task> update, CancellationToken ct)
    {
        if (id == Guid.Empty) throw TicketError.Missing();
        Expected(version);
        var digest = Fingerprint(new { Id = id, Version = version, Payload = payload });
        await BeginAsync(actor, key, ct);
        await store.LockTicketAsync(id, ct);
        var ticket = await store.FindAsync(TicketVisibility.For(actor, scope), id, true, ct) ?? throw TicketError.Missing();
        var receipt = await store.ReceiptAsync(actor.Id, key, ct);
        if (receipt is not null)
        {
            Match(receipt, command, digest);
            return new(ticket.Id, ticket.Reference, receipt.ResultVersion);
        }

        if (ticket.Version != version) throw TicketError.Stale();
        var now = clock.GetUtcNow();
        try { await update(ticket, now); }
        catch (TicketRuleException error) { throw Rule(error); }
        await SaveAsync(actor, key, command, digest, ticket.Id, ticket.Version, now, null, null, ct);
        return new(ticket.Id, ticket.Reference, ticket.Version);
    }

    private async Task<TicketWriteReceipt> ChangeCategoryAsync<T>(TicketActor actor, Guid key, string code, string command,
        T payload, Func<TicketCategory?, TicketCategory> update, CancellationToken ct)
    {
        var digest = Fingerprint(new { Code = code, Payload = payload });
        await BeginAsync(actor, key, ct);
        var receipt = await store.ReceiptAsync(actor.Id, key, ct);
        if (receipt is not null)
        {
            Match(receipt, command, digest);
            return new(receipt.CategoryId ?? throw new InvalidOperationException("Missing CRM receipt outcome."), code, receipt.ResultVersion);
        }

        await store.LockCategoryAsync(code, ct);
        var category = await store.CategoryAsync(code, true, ct);
        var result = Domain(() => update(category));
        await SaveAsync(actor, key, command, digest, null, result.Version, clock.GetUtcNow(), code, result.Id, ct);
        return new(result.Id, code, result.Version);
    }

    private async Task<TicketCategory> ActiveCategoryAsync(string code, CancellationToken ct)
    {
        await store.LockCategoryAsync(code, ct);
        var result = await store.CategoryAsync(code, false, ct) ?? throw CategoryMissing();
        if (!result.IsActive) throw new TicketError("crm.category_inactive", 409);
        return result;
    }

    private Task BeginAsync(TicketActor actor, Guid key, CancellationToken ct)
    {
        if (key == Guid.Empty) throw new TicketError("crm.invalid_idempotency_key", 400);
        if (Transaction.Current is null) throw new InvalidOperationException("CRM writes require the host transaction.");
        return store.LockWriteAsync(actor.Id, key, ct);
    }

    private async Task SaveAsync(TicketActor actor, Guid key, string command, string digest, Guid? id,
        int version, DateTimeOffset now, string? category, Guid? categoryId, CancellationToken ct)
    {
        store.Add(new TicketOperationReceipt(actor.Id, key, command, digest, id, version, now, category, categoryId));
        await store.SaveAsync(ct);
        // Never catch/return a success on audit failure. Neither write is committed here.
        await audit.WriteAsync("Crm", command, id.HasValue ? "Ticket" : "TicketCategory", id ?? categoryId!.Value,
            "Succeeded", null, actor.Id, ct);
    }

    private static void Require(TicketActor actor, string operation)
    {
        actor.Require(TicketPermissions.Read);
        actor.Require(operation);
    }

    private static void Expected(int version)
    {
        if (version <= 0) throw TicketError.Invalid();
    }

    internal static string CategoryCode(string? code) => Domain(() => TicketText.CategoryCode(code));
    private static string? Reason(string? reason) => reason is null ? null : Domain(() => TicketText.Reason(reason));
    private static string Fingerprint<T>(T payload) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));

    private static void Match(TicketOperationReceipt receipt, string command, string digest)
    {
        if (receipt.Command != command || receipt.PayloadFingerprint != digest) throw new TicketError("crm.idempotency_conflict", 409);
    }

    private static T Domain<T>(Func<T> action)
    {
        try { return action(); }
        catch (TicketRuleException error) { throw Rule(error); }
    }

    private static TicketError Rule(TicketRuleException error) => new($"crm.{error.Code}", error.IsConflict ? 409 : 400);
    private static TicketError CustomerMissing() => new("crm.customer_not_found", 404);
    private static TicketError CategoryMissing() => new("crm.category_not_found", 404);
}
