using System.Globalization;
using RY.Ledger.Application;
using RY.Ledger.Contracts;
using RY.Ledger.Domain;

namespace RY.Ledger.Infrastructure;

internal sealed partial class LedgerEngine
{
    public async Task<JournalView> JournalAsync(Guid id, CancellationToken ct)
    {
        JournalView? header = null;
        var lines = await Read(ct, r =>
        {
            header ??= new JournalView(id, r.GetString(0), r.GetString(1), r.GetString(2), r.GetFieldValue<DateOnly>(3),
                r.GetGuid(4), r.GetString(5), r.GetString(6), r.GetString(7), r.GetString(8), r.GetString(9),
                StringField(r, 10), r.GetString(11), r.GetFieldValue<DateTimeOffset>(12), r.GetGuid(13),
                NullableField<DateTimeOffset>(r, 14), NullableField<Guid>(r, 15), NullableField<DateTimeOffset>(r, 16),
                NullableField<Guid>(r, 17), NullableField<Guid>(r, 18), NullableField<Guid>(r, 19), StringField(r, 20),
                NullableField<Guid>(r, 21), NullableField<DateTimeOffset>(r, 22), r.GetInt32(23), NullableField<Guid>(r, 24),
                [], "0", "0");
            return new LineView(r.GetGuid(25), r.GetInt32(26), r.GetGuid(27), r.GetString(28), r.GetString(29),
                NullableField<Guid>(r, 30), r.GetString(31), r.GetString(32), r.GetString(33), StringField(r, 34),
                StringField(r, 35), StringField(r, 36));
        }, """
            select j.journal_number,j.journal_type,j.status,j.accounting_date,j.period_id,j.description,j.currency,
                j.source_module,j.source_event_type,j.source_reference_id,j.external_reference,j.correlation_id,
                j.created_at,j.created_by,j.submitted_at,j.submitted_by,j.posted_at,j.posted_by,j.reversal_of_id,
                j.corrects_id,j.decision_reason,j.decided_by,j.decided_at,j.version,rev.id,
                l.id,l.line_number,l.account_id,a.code,a.name,l.party_id,l.direction,l.amount_rial::text,l.currency,
                l.description,l.business_reference_type,l.business_reference_id
            from ledger.journals j join ledger.journal_lines l on l.journal_id=j.id join ledger.accounts a on a.id=l.account_id
            left join ledger.journals rev on rev.reversal_of_id=j.id and rev.status in ('Posted','PendingApproval')
            where j.id=$1 order by l.line_number
            """, id);
        if (header == null) throw Missing();
        var journal = header with { Lines = lines };
        var totals = journal.Entry(draft: true);
        return journal with { DebitRial = totals.Debit.AmountRial.ToString(CultureInfo.InvariantCulture),
            CreditRial = totals.Credit.AmountRial.ToString(CultureInfo.InvariantCulture) };
    }

    public async Task<JournalChange[]> HistoryAsync(Guid id, CancellationToken ct)
    {
        var journal = await JournalAsync(id, ct);
        var changes = new List<JournalChange> { new("Draft", journal.CreatedBy, journal.CreatedAt, null) };
        if (journal.SubmittedAt.HasValue)
            changes.Add(new("PendingApproval", journal.SubmittedBy!.Value, journal.SubmittedAt.Value,
                journal.ReversalOfId.HasValue ? journal.Description : null));
        if (journal.DecidedAt.HasValue)
            changes.Add(new(journal.Status, journal.DecidedBy!.Value, journal.DecidedAt.Value, journal.DecisionReason));
        return changes.ToArray();
    }

    private async Task<Guid> Validate(JournalEntry entry, DateOnly date, CancellationToken ct)
    {
        var period = await FindAsync(date, ct);
        AccountingRules.CheckPeriod(period, date);
        var accountIds = entry.Lines.Select(l => l.AccountId).Distinct().ToArray();
        var partyIds = entry.Lines.Where(l => l.PartyId.HasValue).Select(l => l.PartyId!.Value).Distinct().ToArray();
        var accounts = (await Read(ct, Account, Accounts + " where id=any($1)", accountIds)).ToDictionary(a => a.Id);
        var parties = partyIds.Length == 0 ? new Dictionary<Guid, PartyView>() :
            (await Read(ct, Party, Parties + " where id=any($1)", partyIds)).ToDictionary(p => p.Id);
        foreach (var line in entry.Lines)
        {
            if (!accounts.TryGetValue(line.AccountId, out var account)) throw new LedgerException("ledger.invalid_account");
            PartyView? party = null;
            if (line.PartyId.HasValue && !parties.TryGetValue(line.PartyId.Value, out party))
                throw new LedgerException("ledger.invalid_party");
            AccountingRules.CheckAccount(account, party);
        }
        return period!.Id;
    }

    private async Task WriteLines(Guid id, JournalEntry entry, CancellationToken ct)
    {
        var lines = entry.Lines;
        if (lines.Any(l => string.IsNullOrWhiteSpace(l.BusinessReferenceType) != string.IsNullOrWhiteSpace(l.BusinessReferenceId)))
            throw new LedgerException("ledger.invalid_reference");
        await Execute(ct, """
            insert into ledger.journal_lines(id,journal_id,line_number,account_id,party_id,direction,amount_rial,currency,
                description,business_reference_type,business_reference_id)
            select gen_random_uuid(),$1,n,account,party,side,amount,'IRR',memo,kind,ref
            from unnest($2::uuid[],$3::uuid[],$4::text[],$5::bigint[],$6::text[],$7::text[],$8::text[])
                 with ordinality as x(account,party,side,amount,memo,kind,ref,n)
            """, id, lines.Select(l => l.AccountId).ToArray(), lines.Select(l => l.PartyId).ToArray(),
            lines.Select(l => l.Direction).ToArray(), lines.Select(l => l.Amount.AmountRial).ToArray(),
            lines.Select(l => Optional(l.Description, 1000)).ToArray(), lines.Select(l => Optional(l.BusinessReferenceType)).ToArray(),
            lines.Select(l => Optional(l.BusinessReferenceId)).ToArray());
    }

    private async Task<Guid> Insert(JournalEntry entry, string type, DateOnly date, string description, string? external,
        Guid? reversal, Guid? corrects, Operator actor, CancellationToken ct, string? source = null,
        string? eventType = null, string? reference = null, string? correlation = null)
    {
        var id = Guid.NewGuid();
        var period = await Validate(entry, date, ct);
        if (corrects.HasValue && (await JournalAsync(corrects.Value, ct)).Status != "Rejected")
            throw new LedgerException("ledger.invalid_correction", 409);
        await Execute(ct, """
            insert into ledger.journals(id,journal_type,status,accounting_date,period_id,description,currency,source_module,
                source_event_type,source_reference_id,external_reference,correlation_id,created_at,created_by,reversal_of_id,corrects_id)
            values($1,$2,'Draft',$3,$4,$5,'IRR',$6,$7,$8,$9,$10,$11,$12,$13,$14)
            """, id, type, date, period, Text(description, 1000), source ?? "Backoffice", eventType ?? "ManualJournal",
            reference ?? id.ToString(), Optional(external), Text(correlation ?? actor.CorrelationId), clock.GetUtcNow(), actor.Id, reversal, corrects);
        await WriteLines(id, entry, ct);
        await Audit(actor, "JournalCreated", "Journal", id);
        return id;
    }

    private async Task Submit(Guid id, Operator actor, CancellationToken ct)
    {
        await Execute(ct, """
            update ledger.journals set status='PendingApproval',submitted_at=$2,submitted_by=$3,version=version+1 where id=$1
            """, id, clock.GetUtcNow(), actor.Id);
        await Audit(actor, "JournalSubmitted", "Journal", id);
    }

    // The guarded status change is the only projection writer (PostgreSQL trigger).
    private async Task<JournalView> FinalizePosting(Guid id, Operator actor, string? reason, CancellationToken ct)
    {
        var pending = await JournalAsync(id, ct);
        if (pending.Status != "PendingApproval") throw new LedgerException("ledger.invalid_state", 409);
        var entry = pending.Entry();
        if (await Validate(entry, pending.AccountingDate, ct) != pending.PeriodId) throw new LedgerException("ledger.period_mismatch", 409);
        if (pending.ReversalOfId is Guid originalId)
        {
            var original = await JournalAsync(originalId, ct);
            if (original.Status != "Posted" || original.ReversalOfId != null || !original.Entry().Reverse().Lines.SequenceEqual(entry.Lines))
                throw new LedgerException("ledger.invalid_reversal", 409);
        }
        await GuardOperatingCash(pending, ct);
        await Execute(ct, """
            update ledger.journals set status='Posted',posted_by=$2,posted_at=$3,decided_by=$2,decided_at=$3,
                decision_reason=$4,version=version+1 where id=$1
            """, id, actor.Id, clock.GetUtcNow(), Optional(reason, 1000));
        await Audit(actor, "JournalPosted", "Journal", id);
        return await JournalAsync(id, ct);
    }
}
