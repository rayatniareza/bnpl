using RY.Ledger.Application;
using RY.Ledger.Contracts;
using RY.Ledger.Domain;

namespace RY.Ledger.Infrastructure;

internal sealed partial class LedgerEngine
{
    private async Task<JournalView> Once<T>(string source, string operation, string key, T payload,
        CancellationToken ct, Func<Task<JournalView>> apply)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200 || key.Any(c => c is < '!' or > '~' or ','))
            throw new LedgerException("ledger.idempotency_key");
        var fingerprint = PostingRules.Fingerprint(payload);
        var existing = await Read(ct, r => (Fingerprint: r.GetString(0), Journal: r.GetGuid(1)), """
            select request_fingerprint,journal_id from ledger.idempotency
            where trusted_source=$1 and operation_type=$2 and idempotency_key=$3
            """, source, operation, key);
        if (existing.Length != 0)
        {
            if (existing[0].Fingerprint != fingerprint) throw new LedgerException("ledger.idempotency_conflict", 409);
            return (await JournalAsync(existing[0].Journal, ct)) with { IsIdempotentReplay = true };
        }
        var result = await apply();
        await Execute(ct, """
            insert into ledger.idempotency(trusted_source,operation_type,idempotency_key,request_fingerprint,journal_id,created_at)
            values($1,$2,$3,$4,$5,$6)
            """, source, operation, key, fingerprint, result.Id, clock.GetUtcNow());
        return result;
    }

    public Task<PostingResult> PostAsync(PostJournalCommand command, CancellationToken ct)
    {
        Trusted(command.SourceModule);
        if (command.PostingLines is not { Count: >= 2 and <= 500 }) throw new LedgerException("ledger.line_count");
        var request = command with { CorrelationId = null, PostingLines = command.PostingLines.ToArray() };
        return Mutate(SystemActor, ct, async () =>
        {
            var journal = await Once(request.SourceModule, "Post", request.IdempotencyKey, request, ct, async () =>
            {
                var eventType = Text(request.SourceEventType);
                var reference = Text(request.SourceReferenceId);
                if (eventType == "JournalReversal") throw new LedgerException("ledger.reserved_event");
                var duplicates = await Read(ct, r => r.GetGuid(0), """
                    select id from ledger.journals where source_module=$1 and source_event_type=$2
                    and source_reference_id=$3 and status='Posted'
                    """, request.SourceModule, eventType, reference);
                if (duplicates.Length > 0) throw new LedgerException("ledger.duplicate_event", 409);
                var entry = new JournalEntry(request.PostingLines.Select(l => l == null
                    ? throw new LedgerException("ledger.lines")
                    : new JournalLine(l.AccountId, l.PartyId, l.Direction, l.Amount, l.Description,
                        l.BusinessReferenceType, l.BusinessReferenceId)), request.Currency);
                var id = await Insert(entry, "SystemPosting", request.AccountingDate, request.Description,
                    request.ExternalReference, null, null, SystemActor, ct, request.SourceModule, eventType, reference,
                    command.CorrelationId ?? Guid.NewGuid().ToString());
                await Submit(id, SystemActor, ct);
                return await FinalizePosting(id, SystemActor, null, ct);
            });
            return journal.Result();
        });
    }

    public Task<PostingResult> ReverseAsync(ReverseJournalCommand command, CancellationToken ct)
    {
        Trusted(command.SourceModule);
        return Mutate(SystemActor, ct, async () =>
        {
            var journal = await Once(command.SourceModule, "Reverse", command.IdempotencyKey,
                command with { CorrelationId = null }, ct, async () =>
                {
                    var id = await Reverse(command.JournalEntryId, new(command.AccountingDate, command.Reason),
                        SystemActor, ct, command.SourceModule, command.CorrelationId ?? Guid.NewGuid().ToString());
                    return await FinalizePosting(id, SystemActor, command.Reason, ct);
                });
            return journal.Result();
        });
    }

    private async Task<Guid> Reverse(Guid id, ReversalInput input, Operator actor, CancellationToken ct,
        string? module = null, string? correlation = null)
    {
        var original = await JournalAsync(id, ct);
        if (module != null && module != original.SourceModule) throw Missing();
        if (original.Status != "Posted" || original.ReversalOfId.HasValue) throw new LedgerException("ledger.invalid_reversal", 409);
        if (original.ReversalId.HasValue) throw new LedgerException("ledger.already_reversed", 409);
        var reversal = await Insert(original.Entry().Reverse(), "Reversal", input.AccountingDate,
            Text(input.Reason, 1000), original.ExternalReference, id, null, actor, ct, module, "JournalReversal", id.ToString(), correlation);
        await Submit(reversal, actor, ct);
        await Audit(actor, "ReversalRequested", "Journal", reversal, "FullReversal");
        return reversal;
    }
}
