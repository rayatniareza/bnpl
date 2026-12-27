using System.Globalization;
using System.Transactions;
using Microsoft.Extensions.Hosting;
using RY.Ledger.Application;
using RY.Ledger.Contracts;

namespace RY.Ledger.Infrastructure;

internal sealed partial class LedgerEngine
{
    public async Task<OperatingCashHoldView[]> ActiveHoldsAsync(int page, CancellationToken ct)
    {
        if (page is < 1 or > 100_000) throw new LedgerException("ledger.cash_hold_page", 400);
        return await Read(ct, r => new OperatingCashHoldView(r.GetString(0), r.GetString(1),
            r.GetInt64(2).ToString(CultureInfo.InvariantCulture), r.GetString(3), r.GetFieldValue<DateTimeOffset>(4)), """
            select source,reference,amount_rial,state,created_at from ledger.operating_cash_holds
            where state='Active' order by created_at,source,reference limit 100 offset $1
            """, (page - 1) * 100);
    }

    public async Task<OperatingCashHoldView?> FindAsync(string sourceModule, string reference, CancellationToken ct)
    {
        Trusted(sourceModule);
        if (sourceModule is not ("Settlement" or "Treasury" or "Orders") || !Guid.TryParseExact(reference, "N", out _))
            throw new LedgerException("ledger.cash_hold_reference", 400);
        var rows = await Read(ct, r => new OperatingCashHoldView(r.GetString(0), r.GetString(1),
            r.GetInt64(2).ToString(CultureInfo.InvariantCulture), r.GetString(3), r.GetFieldValue<DateTimeOffset>(4)), """
            select source,reference,amount_rial,state,created_at from ledger.operating_cash_holds
            where source=$1 and reference=$2
            """, sourceModule, reference);
        return rows.SingleOrDefault();
    }

    private void RequireCashContext(string source, string reference)
    {
        Trusted(source);
        if (environment?.IsDevelopment() != true || Transaction.Current is null ||
            source is not ("Settlement" or "Treasury" or "Orders") || !Guid.TryParseExact(reference, "N", out _))
            throw new LedgerException("ledger.cash_guard_required");
    }

    private async Task<(long Amount, string State)?> CashHold(string source, string reference, CancellationToken ct)
    {
        var result = await Read(ct, r => (r.GetInt64(0), r.GetString(1)), """
            select amount_rial,state from ledger.operating_cash_holds where source=$1 and reference=$2
            """, source, reference);
        return result.Length == 0 ? null : result.Single();
    }

    private async Task<decimal> BankCash(CancellationToken ct) => (await Read(ct, r => r.GetDecimal(0), """
        select coalesce((select b.total_debit-b.total_credit from ledger.balances b
            join ledger.accounts a on a.id=b.account_id
            where a.code='1110' and b.party_id is null and b.currency='IRR'),0)
        """)).Single();

    private async Task<decimal> HeldCash(CancellationToken ct) => (await Read(ct, r => r.GetDecimal(0), """
        select coalesce(sum(amount_rial),0) from ledger.operating_cash_holds where state='Active'
        """)).Single();

    public async Task<bool> HoldAsync(string sourceModule, string reference, long amountRial, CancellationToken ct)
    {
        RequireCashContext(sourceModule, reference);
        if (amountRial <= 0) throw new LedgerException("ledger.cash_invalid_amount");
        await AcquireWriteLock(ct);
        if (await CashHold(sourceModule, reference, ct) is { } existing)
        {
            if (existing.Amount != amountRial || existing.State != "Active") throw new LedgerException("ledger.cash_hold_conflict", 409);
            return true;
        }
        if (await BankCash(ct) - await HeldCash(ct) < amountRial) return false;
        await Execute(ct, """
            insert into ledger.operating_cash_holds (source,reference,amount_rial,state,created_at)
            values ($1,$2,$3,'Active',$4)
            """, sourceModule, reference, amountRial, clock.GetUtcNow());
        return true;
    }

    public async Task ReleaseAsync(string sourceModule, string reference, CancellationToken ct)
    {
        RequireCashContext(sourceModule, reference);
        await AcquireWriteLock(ct);
        await Execute(ct, """
            update ledger.operating_cash_holds set state='Released',finished_at=$3
            where source=$1 and reference=$2 and state='Active'
            """, sourceModule, reference, clock.GetUtcNow());
    }

    private async Task GuardOperatingCash(JournalView journal, CancellationToken ct)
    {
        var outflow = journal.Lines.Where(l => l.AccountCode == "1110").Sum(l =>
            (l.Direction == "Credit" ? 1m : -1m) * decimal.Parse(l.AmountRial, CultureInfo.InvariantCulture));
        if (outflow <= 0) return;
        var requiresHold = (journal.SourceModule, journal.SourceEventType) is
            ("Settlement", "MerchantPaid") or ("Treasury", "FundingRepaid") or ("Orders", "RefundPaid");
        var own = requiresHold ? await CashHold(journal.SourceModule, journal.SourceReferenceId, ct) : null;
        if (requiresHold && (own is not { State: "Active" } || own.Value.Amount != outflow))
            throw new LedgerException("ledger.cash_hold_missing", 409);
        var total = await HeldCash(ct);
        if ((requiresHold || total > 0) && await BankCash(ct) - outflow < total - (own?.Amount ?? 0L))
            throw new LedgerException("ledger.cash_held", 409);
        if (requiresHold)
            await Execute(ct, """
                update ledger.operating_cash_holds set state='Consumed',finished_at=$3,journal_id=$4
                where source=$1 and reference=$2 and state='Active'
                """, journal.SourceModule, journal.SourceReferenceId, clock.GetUtcNow(), journal.Id);
    }
}
