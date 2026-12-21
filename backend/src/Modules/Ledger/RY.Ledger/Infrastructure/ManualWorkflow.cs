using RY.Ledger.Application;
using RY.Ledger.Contracts;

namespace RY.Ledger.Infrastructure;

internal sealed partial class LedgerEngine
{
    private static string Scope(Operator actor) => $"Backoffice:{actor.Id:N}";

    public Task<JournalView> CreateDraftAsync(JournalInput input, string? key, Operator actor, CancellationToken ct)
    {
        async Task<JournalView> Create()
        {
            var id = await Insert(input.Entry(), input.JournalType, input.AccountingDate, input.Description,
                input.ExternalReference, null, input.CorrectsId, actor, ct);
            return await JournalAsync(id, ct);
        }
        return Mutate(actor, ct, () => key == null ? Create() : Once(Scope(actor), "CreateDraft", key, input, ct, Create));
    }

    public Task<JournalView> EditDraftAsync(Guid id, JournalInput input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        var draft = await JournalAsync(id, ct);
        draft.Transition("Draft", actor, input.Version);
        if (draft.CorrectsId != input.CorrectsId || draft.ReversalOfId.HasValue) throw new LedgerException("ledger.invalid_reference");
        var entry = input.Entry();
        var period = await Validate(entry, input.AccountingDate, ct);
        await Execute(ct, """
            update ledger.journals set journal_type=$2,description=$3,external_reference=$4,period_id=$5,
                accounting_date=$6,version=version+1 where id=$1
            """, id, input.JournalType, Text(input.Description, 1000), Optional(input.ExternalReference), period, input.AccountingDate);
        await Execute(ct, "delete from ledger.journal_lines where journal_id=$1", id);
        await WriteLines(id, entry, ct);
        await Audit(actor, "JournalEdited", "Journal", id);
        return await JournalAsync(id, ct);
    });

    public Task<JournalView> SubmitAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        var draft = await JournalAsync(id, ct);
        draft.Transition("PendingApproval", actor, input.Version);
        if (draft.ReversalOfId.HasValue) throw new LedgerException("ledger.invalid_state", 409);
        await Validate(draft.Entry(), draft.AccountingDate, ct);
        await Submit(id, actor, ct);
        return await JournalAsync(id, ct);
    });

    public Task<JournalView> ApproveAsync(Guid id, ActionInput input, string key, Operator actor, CancellationToken ct) =>
        Mutate(actor, ct, async () =>
        {
            var journal = await JournalAsync(id, ct);
            var reversal = journal.ReversalOfId.HasValue;
            if (reversal && !actor.CanApproveReversal) throw new LedgerException("ledger.forbidden", 403);
            return await Once(Scope(actor), "Approve", key, new { id, input }, ct, async () =>
            {
                journal.Transition("Posted", actor, input.Version);
                await Audit(actor, reversal ? "ReversalApproved" : "JournalApproved", "Journal", id);
                return await FinalizePosting(id, actor, input.Reason, ct);
            });
        });

    public Task<JournalView> RequestReversalAsync(Guid id, ReversalInput input, string key, Operator actor, CancellationToken ct) =>
        Mutate(actor, ct, () => Once(Scope(actor), "RequestReversal", key, new { id, input }, ct, async () =>
            await JournalAsync(await Reverse(id, input, actor, ct), ct)));

    public Task<JournalView> CancelAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct) =>
        Decide(id, input, "Cancelled", actor, ct);
    public Task<JournalView> RejectAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct) =>
        Decide(id, input, "Rejected", actor, ct);

    private Task<JournalView> Decide(Guid id, ActionInput input, string status, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        var journal = await JournalAsync(id, ct);
        journal.Transition(status, actor, input.Version);
        var reason = status == "Rejected" ? Text(input.Reason, 1000) : Optional(input.Reason, 1000);
        await Execute(ct, """
            update ledger.journals set status=$2,decision_reason=$3,decided_at=$4,decided_by=$5,version=version+1 where id=$1
            """, id, status, reason, clock.GetUtcNow(), actor.Id);
        await Audit(actor, "Journal" + status, "Journal", id, status);
        return await JournalAsync(id, ct);
    });
}
