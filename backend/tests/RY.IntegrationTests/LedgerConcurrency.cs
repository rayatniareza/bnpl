using System.Diagnostics;
using Npgsql;
using RY.Ledger.Application;
using RY.Ledger.Contracts;

namespace RY.IntegrationTests;

public sealed partial class LedgerTests
{
    // Queue independent sessions behind the engine's transaction lock before letting either side win.
    private async Task<T[]> Race<T>(int count, Func<int, Task<T>> operation)
    {
        await using var blocker = await sql.OpenConnectionAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using var acquire = new NpgsqlCommand("SELECT pg_advisory_xact_lock(804004)", blocker);
        await acquire.ExecuteNonQueryAsync();
        var tasks = Enumerable.Range(0, count).Select(operation).ToArray();
        var timer = Stopwatch.StartNew();
        long waiting;
        do
        {
            waiting = await Scalar<long>("""
                SELECT count(DISTINCT pid) FROM pg_locks WHERE locktype='advisory' AND NOT granted
                    AND objid=804004 AND database=(SELECT oid FROM pg_database WHERE datname=current_database())
                """);
            if (waiting == count || tasks.Any(t => t.IsCompleted)) break;
            await Task.Delay(10);
        } while (timer.Elapsed < TimeSpan.FromSeconds(10));
        await transaction.CommitAsync();
        var results = await Task.WhenAll(tasks);
        Assert.Equal(count, waiting);
        return results;
    }

    private static async Task<string> Outcome(Func<Task> action)
    {
        try { await action(); return "success"; }
        catch (LedgerException e) when (e.Status == 409) { return e.Code; }
    }

    [Fact]
    public async Task Fifty_identical_commands_commit_once()
    {
        var results = await Race(50, _ => Post("identical", Pair(21)));
        var first = Assert.Single(results, r => !r.IsIdempotentReplay);
        Assert.All(results, r => Assert.Equal(first, r with { IsIdempotentReplay = false }));
        await CheckBooks(1, 2);
        await Position("1110", 21);
        await Position("3110", -21);
        await CheckEvidence(first.JournalEntryId);
    }

    [Fact]
    public async Task Fifty_independent_commands_update_same_pair_without_lost_writes()
    {
        var results = await Race(50, i => Post($"independent-{i}", Pair(i + 1)));
        Assert.Equal(50, results.Select(r => r.JournalEntryId).Distinct().Count());
        Assert.All(results, r => Assert.False(r.IsIdempotentReplay));
        await CheckBooks(50, 100);
        await Position("1110", 1275);
        await Position("3110", -1275);
    }

    [Fact]
    public async Task First_party_position_is_unique_under_contention()
    {
        await Race(10, i => Post($"party-{i}", [new("1210", i + 1, Customer), new("3110", -i - 1)]));
        Assert.Equal(1, await Scalar<long>("SELECT count(*) FROM ledger.balances WHERE party_id IS NOT NULL"));
        await CheckBooks(10, 20);
        await Position("1210", 55, Customer);
        await Position("1210", 55);
        await Position("3110", -55);
    }

    [Fact]
    public async Task Only_one_independent_reversal_wins()
    {
        var original = await Post("original", Purchase);
        var outcomes = await Race(4, i => Outcome(() => Reverse(original.JournalEntryId, $"attempt-{i}")));
        Assert.Single(outcomes, s => s == "success");
        Assert.All(outcomes, s => Assert.Contains(s, new[] { "success", "ledger.already_reversed" }));
        await CheckBooks(2, 8);
        await AllPositionsZero();
    }

    [Fact]
    public async Task Conflicting_amount_loses_and_remains_a_conflict()
    {
        var outcomes = await Race(2, i => Outcome(() => Post("conflict", Pair(i + 1))));
        Assert.Single(outcomes, s => s == "ledger.idempotency_conflict");
        var winner = Array.IndexOf(outcomes, "success") + 1;
        Assert.True(winner > 0);
        Assert.Equal("ledger.idempotency_conflict", await Outcome(() => Post("conflict", Pair(3 - winner))));
        Assert.True((await Post("conflict", Pair(winner))).IsIdempotentReplay);
        await CheckBooks(1, 2);
        await Position("1110", winner);
        await Position("3110", -winner);
    }

    [Theory]
    [InlineData(true, "ledger.period_closed")]
    [InlineData(false, "ledger.account_disabled")]
    public async Task Close_or_suspend_serializes_with_posting(bool close, string rejection)
    {
        var asset = await Manual(m => m.CreateAccountAsync(new("TESTBANK", "Test bank", "Asset", "Debit", true,
            null, null, "Prohibited", null, "IRR"), maker, default));
        accounts.Add(asset.Code, asset.Id);
        Entry[] entries = [new(asset.Code, 31), new("3110", -31)];
        async Task Control()
        {
            if (close)
                await Manual(m => m.ClosePeriodAsync(period.Id, new(period.Version, "Close synthetic period"), maker, default));
            else
                await Manual(m => m.EditAccountAsync(asset.Id, new(asset.Name, null, "Suspended", asset.Version,
                    "Suspend synthetic account"), maker, default));
        }
        var results = await Race(2, i => i == 0 ? Outcome(Control) : Outcome(() => Post("during", entries)));
        Assert.Equal("success", results[0]);
        Assert.Contains(results[1], new[] { "success", rejection });
        Assert.Equal(rejection, await Outcome(() => Post("after", entries)));
        var posted = results[1] == "success";
        await CheckBooks(posted ? 1 : 0, posted ? 2 : 0);
        if (posted)
        {
            await Position(asset.Code, 31);
            await Position("3110", -31);
        }
    }

    [Fact]
    public async Task Two_approvers_post_one_pending_journal_once()
    {
        var draft = await Manual(m => m.CreateDraftAsync(new("Standard", Day, "Synthetic approval", "IRR", null, null, null,
            [new(accounts["1110"], null, "Debit", "75", "IRR", null, null, null),
             new(accounts["3110"], null, "Credit", "75", "IRR", null, null, null)]), null, maker, default));
        var pending = await Manual(m => m.SubmitAsync(draft.Id, new(draft.Version, null), maker, default));
        Operator[] approvers = [Actor(), Actor()];
        var outcomes = await Race(2, i => Outcome(() => Manual(m => m.ApproveAsync(pending.Id,
            new(pending.Version, null), $"approval-key-{i}", approvers[i], default))));
        Assert.Single(outcomes, s => s == "success");
        var winner = Array.IndexOf(outcomes, "success");
        Assert.Contains(outcomes[1 - winner], new[] { "ledger.version", "ledger.invalid_state" });
        Assert.Equal(approvers[winner].Id, await Scalar<Guid>("SELECT posted_by FROM ledger.journals"));
        await CheckBooks(1, 2);
        await Position("1110", 75);
        await Position("3110", -75);
    }
}
