using Microsoft.Extensions.DependencyInjection;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;

namespace RY.IntegrationTests;

public sealed partial class LedgerTests
{
    private static readonly DateOnly Day = new(2025, 5, 1);
    private const long Million = 1_000_000;
    private const string Customer = "Customer", Merchant = "Merchant", Partner = "FundingPartner";
    private sealed record Entry(string Code, long Signed, string? Party = null);
    private static readonly Entry[] Purchase = [new("1210", 90 * Million, Customer), new("1120", 30 * Million),
        new("2110", -114 * Million, Merchant), new("2220", -6 * Million)];

    private async Task Position(string code, long signed, string? party = null)
    {
        await using var command = sql.CreateCommand("""
            SELECT b.total_debit-b.total_credit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id
            WHERE a.code=$1 AND b.party_id IS NOT DISTINCT FROM $2 AND b.currency='IRR'
            """);
        command.Parameters.AddWithValue(code);
        command.Parameters.Add(new Npgsql.NpgsqlParameter<Guid?> { TypedValue = party is null ? null : parties[party] });
        Assert.Equal(signed, Assert.IsType<decimal>(await command.ExecuteScalarAsync()));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    [InlineData("D")]
    [InlineData("E")]
    [InlineData("F")]
    [InlineData("G")]
    [InlineData("J")]
    public async Task Financial_cycle(string through)
    {
        var journals = 0;
        var lines = 0;
        async Task Record(string reference, params Entry[] entries)
        {
            await Post(reference, entries, Day.AddDays(journals));
            journals++;
            lines += entries.Length;
            await CheckBooks(journals, lines);
        }

        await Record("Capital", new("1110", 1000 * Million), new("3110", -1000 * Million));
        await Position("1110", 1000 * Million);
        await Position("3110", -1000 * Million);
        if (through == "A") return;

        await Record("Funding", new("1110", 500 * Million), new("2140", -500 * Million, Partner));
        await Position("1110", 1500 * Million);
        await Position("2140", -500 * Million, Partner);
        if (through == "B") return;

        await Record("Purchase", Purchase);
        await Position("1210", 90 * Million, Customer);
        await Position("2110", -114 * Million, Merchant);
        await Position("1120", 30 * Million);
        await Position("2220", -6 * Million);
        if (through == "C") return;

        await Record("Reconciliation", new("1110", 30 * Million), new("1120", -30 * Million));
        await Position("1120", 0);
        await Position("1110", 1530 * Million);
        if (through == "D") return;

        await Record("Settlement", new("2110", 114 * Million, Merchant), new("1110", -114 * Million));
        await Position("2110", 0, Merchant);
        await Position("1110", 1416 * Million);
        if (through == "E") return;

        for (var installment = 1; installment <= 3; installment++)
        {
            await Record($"Repayment-{installment}", new("1110", 30 * Million), new("1210", -30 * Million, Customer));
            await Position("1210", (3 - installment) * 30 * Million, Customer);
        }
        if (through == "F") return;

        await Record("Illustration", new("2220", 6 * Million), new("4110", -6 * Million));
        await Position("2220", 0);
        await Position("4110", -6 * Million);
        if (through == "G") return;

        await Position("1110", 1_506_000_000);
        await Position("1210", 0);
        await Position("2110", 0);
        await Position("1120", 0);
        await Position("2140", -500_000_000);
        await Position("3110", -1_000_000_000);
        await Position("2140", -500_000_000, Partner);
        await Position("1210", 0, Customer);
        await Position("2110", 0, Merchant);
        Assert.Equal(9, await Scalar<long>("SELECT count(DISTINCT source_reference_id) FROM ledger.journals"));
        await using var scope = services.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<IReportReader>();
        var trial = await reports.ReadAsync(ReportKind.TrialBalance, new(), false, default);
        Assert.True(trial.Balanced);
        Assert.Equal("0", trial.DifferenceRial);
        Assert.Equal("1860000000", trial.DebitRial);
        Assert.Equal(trial.DebitRial, trial.CreditRial);
        Assert.Equal("1506000000", trial.ClosingDebitRial);
        Assert.Equal(trial.ClosingDebitRial, trial.ClosingCreditRial);
        var bank = await reports.ReadAsync(ReportKind.GeneralLedger, new(From: Day.AddDays(4), AccountId: accounts["1110"]), false, default);
        Assert.Equal("1530000000", bank.OpeningRial);
        Assert.Equal("1506000000", bank.ClosingRial);
        var historical = await scope.ServiceProvider.GetRequiredService<IFinancialBalanceQueryService>()
            .GetAsync(accounts["1210"], parties[Customer], Day.AddDays(5));
        Assert.Equal("60000000", historical?.SignedRial);
    }
}
