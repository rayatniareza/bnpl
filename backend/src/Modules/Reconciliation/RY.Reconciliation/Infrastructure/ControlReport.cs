using System.Globalization;
using System.Transactions;
using RY.Credit.Contracts;
using RY.Ledger.Contracts;
using RY.Lending.Contracts;
using RY.Payments.Contracts;
using RY.Reconciliation.Application;
using RY.Settlement.Contracts;
using RY.Treasury.Contracts;

namespace RY.Reconciliation.Infrastructure;

internal sealed class ControlReport(ILoanBook loans, ICreditUtilizationQuery credit, IMerchantPayables settlement,
    IFundingControlQuery funding, IPaymentReconciliation payments, ILedgerAccountQueryService accounts,
    IFinancialBalanceQueryService balances, ICreditReconciliationQuery creditIntegrity, TimeProvider clock) : IControlReport
{
    private static string WireAmount(decimal amount)
    {
        // PostgreSQL numeric results may retain a decimal scale even when the value is integral.
        // Check before normalizing so an accounting discrepancy cannot be hidden by rounding.
        if (decimal.Truncate(amount) != amount) throw new StatementError("reconciliation.non_integral_balance", 409);
        return amount.ToString("0", CultureInfo.InvariantCulture);
    }

    private static ControlLine Compare(string name, decimal expected, decimal observed) => new(name,
        WireAmount(expected), WireAmount(observed), expected == observed);

    public async Task<ControlSnapshot> Get(CancellationToken ct)
    {
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.RepeatableRead, Timeout = TimeSpan.FromSeconds(30) },
            TransactionScopeAsyncFlowOption.Enabled);
        var date = clock.GetUtcNow();
        var principal = await loans.OutstandingTotalAsync(ct);
        var used = await credit.TotalUtilizedAsync(ct);
        var merchant = await settlement.ControlTotalsAsync(ct);
        var partner = await funding.ExternalOutstandingAsync(ct);
        var psp = await payments.UnsettledPspTotalAsync(ct);
        var creditSnapshot = await creditIntegrity.SnapshotAsync(ct);
        async Task<decimal> Ledger(string code, int sign)
        {
            var account = await accounts.FindAsync(code, ct) ?? throw new StatementError("reconciliation.account_missing", 409);
            var balance = await balances.GetAsync(account.Id, null, null, ct);
            return balance is null ? 0 : sign * decimal.Parse(balance.SignedRial, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }
        ControlLine[] checks = [Compare("CustomerReceivable", principal, await Ledger("1210", 1)),
            Compare("CreditUtilization", principal, used), Compare("MerchantPayable", merchant.PayableRial, await Ledger("2110", -1)),
            Compare("MerchantReceivable", merchant.ReceivableRial, await Ledger("1220", 1)),
            Compare("FundingLiability", partner, await Ledger("2140", -1)), Compare("PspClearing", psp, await Ledger("1120", 1))];
        var unapplied = await payments.CountUnappliedAsync(ct);
        tx.Complete();
        return new(date, "IRR", checks, unapplied, creditSnapshot);
    }
}
