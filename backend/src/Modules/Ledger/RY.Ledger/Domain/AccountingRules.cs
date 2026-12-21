using RY.Ledger.Contracts;
using RY.SharedKernel;

namespace RY.Ledger.Domain;

internal static class AccountingRules
{
    public static bool PartyType(string type) => type is "Customer" or "Merchant" or "Organization" or
        "FundingPartner" or "Bank" or "Internal" or "Platform";

    public static int Level(Guid id, string type, IReadOnlyList<AccountView> ancestors)
    {
        var seen = new HashSet<Guid> { id };
        foreach (var parent in ancestors)
        {
            if (!seen.Add(parent.Id)) throw new LedgerException("ledger.cycle");
            if (parent.IsPosting || parent.AccountType != type || parent.Status != "Active")
                throw new LedgerException("ledger.invalid_parent");
        }
        if (ancestors.Count >= 16) throw new LedgerException("ledger.depth");
        return ancestors.Count + 1;
    }

    public static void CheckAccount(AccountView account, PartyView? party)
    {
        if (!account.IsPosting) throw new LedgerException("ledger.non_posting");
        if (account.Status != "Active") throw new LedgerException("ledger.account_disabled", 409);
        if (account.Currency != "IRR") throw new LedgerException("ledger.currency");
        if (party is null && account.PartyPolicy == "Required") throw new LedgerException("ledger.party_required");
        if (party is not null && (account.PartyPolicy == "Prohibited" || party.Status != "Active" ||
            (account.PartyType != null && account.PartyType != party.PartyType)))
            throw new LedgerException("ledger.incompatible_party");
    }

    public static void CheckPeriod(PeriodView? period, DateOnly date)
    {
        if (period == null || date < period.StartDate || date >= period.EndDateExclusive)
            throw new LedgerException("ledger.period_missing", 409);
        if (period.Status != "Open") throw new LedgerException("ledger.period_closed", 409);
    }

    public static Money NormalBalance(string normal, Money debit, Money credit) => normal switch
    {
        "Debit" => debit - credit,
        "Credit" => credit - debit,
        _ => throw new LedgerException("ledger.normal_balance")
    };
}
