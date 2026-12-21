using Microsoft.Extensions.DependencyInjection;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;

namespace RY.IntegrationTests;

public sealed partial class LedgerTests
{
    private async Task CheckEvidence(Guid id)
    {
        Assert.Equal(id, await Scalar<Guid>("SELECT journal_id FROM ledger.idempotency"));
        Assert.Equal(1, await Scalar<long>("SELECT count(*) FROM ledger.idempotency"));
        Assert.Equal(1, await Scalar<long>($"""
            SELECT count(*) FROM audit.events WHERE "Module"='Ledger' AND "TargetId"='{id}'
                AND "Action"='JournalPosted' AND "Outcome"='Success'
            """));
    }

    private async Task AllPositionsZero() => Assert.Equal(0, await Scalar<long>(
        "SELECT count(*) FROM ledger.balances WHERE total_debit<>total_credit"));

    [Fact]
    public async Task H_reversal_offsets_accounts_and_parties_without_rewriting_history()
    {
        var original = await Post("purchase", Purchase);
        var snapshot = $"""
            SELECT jsonb_build_array(to_jsonb(j), (SELECT jsonb_agg(l ORDER BY line_number)
                FROM ledger.journal_lines l WHERE l.journal_id=j.id))::text
            FROM ledger.journals j WHERE j.id='{original.JournalEntryId}'
            """;
        var before = await Scalar<string>(snapshot);
        var reversal = await Reverse(original.JournalEntryId, "first");
        Assert.Equal(before, await Scalar<string>(snapshot));
        Assert.Equal(original.JournalEntryId, await Scalar<Guid>($"SELECT reversal_of_id FROM ledger.journals WHERE id='{reversal.JournalEntryId}'"));
        Assert.Equal("ledger.already_reversed", await Outcome(() => Reverse(original.JournalEntryId, "second")));
        await CheckBooks(2, 8);
        await AllPositionsZero();
        await using var scope = services.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<IReportReader>();
        var history = await reports.ReadAsync(ReportKind.GeneralLedger, new(AccountId: accounts["1210"]), false, default);
        Assert.Equal(2, history.Total);
        Assert.Contains(history.Items, l => l.JournalId == original.JournalEntryId);
        Assert.Contains(history.Items, l => l.JournalId == reversal.JournalEntryId);
        var trial = await reports.ReadAsync(ReportKind.TrialBalance, new(), false, default);
        Assert.True(trial.Balanced);
        Assert.Equal("0", trial.DifferenceRial);
    }

    [Fact]
    public async Task I_lost_acknowledgement_replays_exact_committed_result()
    {
        async Task Deliver()
        {
            await Post("lost-ack", Purchase);
            throw new IOException("Simulated response loss after commit");
        }
        await Assert.ThrowsAsync<IOException>(Deliver);
        var id = await Scalar<Guid>("SELECT id FROM ledger.journals WHERE status='Posted'");
        await CheckEvidence(id);
        var replay = await Post("lost-ack", Purchase);
        Assert.True(replay.IsIdempotentReplay);
        Assert.Equal(id, replay.JournalEntryId);
        Assert.Equal(await Scalar<string>("SELECT journal_number FROM ledger.journals"), replay.JournalNumber);
        Assert.Equal(await Scalar<DateTime>("SELECT posted_at FROM ledger.journals"), replay.PostedAtUtc.UtcDateTime);
        Assert.Equal(replay, await Post("lost-ack", Purchase));
        await CheckBooks(1, 4);
        await Position("1210", 90 * Million, Customer);
        await Position("2110", -114 * Million, Merchant);
        await CheckEvidence(id);
    }

    [Theory]
    [InlineData("ledger.journals", false)]
    [InlineData("ledger.journal_lines", false)]
    [InlineData("ledger.balances", false)]
    [InlineData("audit.events", false)]
    [InlineData("ledger.journals", true)]
    public async Task Injected_database_error_rolls_back_every_effect_and_allows_retry(string table, bool deferred)
    {
        var audits = await Scalar<long>("SELECT count(*) FROM audit.events");
        // Sequences are not rolled back; the marker proves the intended trigger was reached even
        // when an ambient transaction wraps the deferred exception in a transaction failure.
        await Execute($"""
            CREATE SEQUENCE public.injected;
            CREATE FUNCTION public.fail_write() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM nextval('public.injected');
                RAISE EXCEPTION 'Injected failure at %', TG_TABLE_NAME;
            END $$;
            CREATE {(deferred ? "CONSTRAINT" : "")} TRIGGER fail_write AFTER INSERT ON {table}
                {(deferred ? "DEFERRABLE INITIALLY DEFERRED" : "")} FOR EACH ROW EXECUTE FUNCTION public.fail_write();
            """);
        var failure = await Record.ExceptionAsync(() => Post("retry", Purchase));
        Assert.True(await Scalar<bool>("SELECT is_called FROM public.injected"), failure?.ToString());
        Assert.NotNull(failure);
        await CheckBooks(0, 0);
        Assert.Equal(0, await Scalar<long>("SELECT count(*) FROM ledger.idempotency"));
        Assert.Equal(audits, await Scalar<long>("SELECT count(*) FROM audit.events"));
        await Execute($"DROP TRIGGER fail_write ON {table}");
        var retry = await Post("retry", Purchase);
        Assert.False(retry.IsIdempotentReplay);
        Assert.True((await Post("retry", Purchase)).IsIdempotentReplay);
        await CheckEvidence(retry.JournalEntryId);
        await CheckBooks(1, 4);
        await Position("1210", 90 * Million, Customer);
        await Position("2110", -114 * Million, Merchant);
    }
}
