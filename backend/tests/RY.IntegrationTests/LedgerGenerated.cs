using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;

namespace RY.IntegrationTests;

public sealed partial class LedgerTests
{
    [Fact]
    public async Task Seeded_entries_are_order_independent_reversible_and_reconstructible()
    {
        var random = new Random(40026);
        var batch = Enumerable.Range(0, 24).Select(i =>
        {
            var amount = i == 0 ? 9_007_199_254_740_993L : random.NextInt64(2, 1_000_000_000_000);
            var share = random.NextInt64(1, amount);
            return (i % 3) switch
            {
                0 => Pair(amount),
                1 => [new Entry("1210", share, Customer), new("1120", amount - share), new("2110", -amount, Merchant)],
                _ => [new Entry("1110", amount), new("2140", -amount, Partner)]
            };
        }).ToArray();
        var expected = batch.SelectMany(b => b).GroupBy(e => (e.Code, e.Party))
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Signed));
        var lineCount = batch.Sum(b => b.Length);
        for (var pass = 0; pass < 2; pass++)
        {
            var ids = new List<Guid>();
            foreach (var i in Enumerable.Range(0, batch.Length))
            {
                var index = pass == 0 ? i : batch.Length - 1 - i;
                ids.Add((await Post($"generated-{pass}-{index}", batch[index])).JournalEntryId);
            }
            await CheckBooks((2 * pass + 1) * batch.Length, (2 * pass + 1) * lineCount);
            foreach (var ((code, party), signed) in expected) await Position(code, signed, party);
            foreach (var id in ids) await Reverse(id, id.ToString());
            await CheckBooks((2 * pass + 2) * batch.Length, (2 * pass + 2) * lineCount);
            await AllPositionsZero();
        }

        // Simulate out-of-band projection damage as the isolated test owner, never via an application hook.
        await Execute("""
            ALTER TABLE ledger.balances DISABLE TRIGGER guard_balances;
            UPDATE ledger.balances SET total_credit=total_credit+1 WHERE party_id IS NOT NULL;
            ALTER TABLE ledger.balances ENABLE TRIGGER guard_balances;
            """);
        await using var scope = services.CreateAsyncScope();
        var rebuild = await scope.ServiceProvider.GetRequiredService<IReportReader>().RebuildAsync(default);
        Assert.False(rebuild.Before.Valid);
        Assert.True(rebuild.After.Valid, string.Join(", ", rebuild.After.Discrepancies));
        await CheckBooks(4 * batch.Length, 4 * lineCount);
        await AllPositionsZero();
    }

    [Fact]
    public async Task Thousand_journal_throughput_reports_and_query_plans()
    {
        const int count = 1000;
        var timer = Stopwatch.StartNew();
        PostingResult last = null!;
        for (var i = 1; i <= count; i++)
        {
            Entry[] entries = i % 10 == 0 ? [new("1210", i, Customer), new("2110", -i, Merchant)] : Pair(i);
            last = await Post($"load-{i}", entries, Day.AddDays(i % 30));
        }
        timer.Stop();
        output.WriteLine($"{count} journals in {timer.Elapsed.TotalSeconds:F3} s; {count / timer.Elapsed.TotalSeconds:F2} journals/s");
        await CheckBooks(count, 2 * count);
        await Position("1110", 450_000);
        await Position("1210", 50_500, Customer);
        await using var scope = services.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<IReportReader>();
        async Task<ReportPage> Measure(ReportKind kind, ReportFilter filter)
        {
            timer.Restart();
            var page = await reports.ReadAsync(kind, filter, false, default);
            timer.Stop();
            output.WriteLine($"{kind} {timer.Elapsed.TotalMilliseconds:F2} ms ({page.Items.Count}/{page.Total} rows)");
            Assert.InRange(page.Items.Count, 1, filter.PageSize);
            return page;
        }
        Assert.Equal(1000, (await Measure(ReportKind.Journals, new(Page: 20))).Total);
        Assert.Equal(900, (await Measure(ReportKind.GeneralLedger, new(AccountId: accounts["1110"], Page: 2))).Total);
        Assert.Equal(100, (await Measure(ReportKind.PartyStatement, new(PartyId: parties[Customer]))).Total);
        var trial = await Measure(ReportKind.TrialBalance, new());
        Assert.Equal("500500", trial.DebitRial);
        Assert.Equal("500500", trial.CreditRial);
        Assert.Equal("0", trial.DifferenceRial);

        await Execute("ANALYZE ledger.journals; ANALYZE ledger.journal_lines; ANALYZE ledger.idempotency");
        string[] queries = [
            "SELECT id FROM ledger.accounts WHERE code='1110'",
            $"SELECT id FROM ledger.journals WHERE journal_number='{last.JournalNumber}'",
            "SELECT id FROM ledger.journals WHERE status='Posted' ORDER BY accounting_date DESC,id DESC LIMIT 25",
            "SELECT id FROM ledger.journals WHERE status='Posted' ORDER BY posted_at DESC,id DESC LIMIT 25",
            "SELECT id FROM ledger.journals WHERE status='Posted' AND source_module='Synthetic' AND source_event_type='TestPosting' AND source_reference_id='load-500'",
            $"SELECT amount_rial FROM ledger.journal_lines WHERE party_id='{parties[Customer]}'",
            "SELECT journal_id FROM ledger.idempotency WHERE trusted_source='Synthetic' AND operation_type='Post' AND idempotency_key='ledger-test-load-500'",
            $"SELECT amount_rial FROM ledger.journal_lines WHERE account_id='{accounts["1210"]}' AND journal_id='{last.JournalEntryId}'",
            $"SELECT id FROM ledger.journals WHERE period_id='{period.Id}' LIMIT 25",
            $"SELECT id FROM ledger.journals WHERE reversal_of_id='{last.JournalEntryId}' AND status='Posted'"
        ];
        foreach (var query in queries)
        {
            await using var explain = sql.CreateCommand($"EXPLAIN (ANALYZE, BUFFERS, TIMING OFF) {query}");
            await using var plan = await explain.ExecuteReaderAsync();
            Assert.True(plan.HasRows);
            output.WriteLine(query);
            while (await plan.ReadAsync()) output.WriteLine(plan.GetString(0));
        }
    }
}
