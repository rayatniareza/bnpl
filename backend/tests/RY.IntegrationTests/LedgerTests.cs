using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RY.Audit;
using RY.Ledger;
using RY.Ledger.Application;
using RY.Ledger.Contracts;
using Xunit.Abstractions;

namespace RY.IntegrationTests;

[Collection(nameof(PostgresFixture))]
public sealed partial class LedgerTests(PostgresFixture server, ITestOutputHelper output) : IAsyncLifetime
{
    private readonly string database = $"ledger_{Guid.NewGuid():N}";
    private ServiceProvider services = null!;
    private NpgsqlDataSource sql = null!;
    private readonly Dictionary<string, Guid> accounts = [];
    private readonly Dictionary<string, Guid> parties = [];
    private readonly Operator maker = Actor();
    private PeriodView period = null!;
    private static Operator Actor() => new(Guid.NewGuid(), Guid.NewGuid().ToString(), true);

    public async Task InitializeAsync()
    {
        await using var admin = new NpgsqlConnection(server.Connection);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE {database}", admin);
        await create.ExecuteNonQueryAsync();
        var connection = new NpgsqlConnectionStringBuilder(server.Connection) { Database = database }.ConnectionString;
        var registry = Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = Environments.Development }).Services;
        registry.AddSingleton(TimeProvider.System);
        registry.AddSingleton(_ => NpgsqlDataSource.Create(connection));
        AuditModule.Register(registry, connection);
        LedgerModule.Register(registry, connection);
        services = registry.BuildServiceProvider(validateScopes: true);
        sql = services.GetRequiredService<NpgsqlDataSource>();
        await using var scope = services.CreateAsyncScope();
        await AuditModule.MigrateAsync(scope.ServiceProvider, default);
        await LedgerModule.MigrateAsync(scope.ServiceProvider, default);
        period = await Manual(m => m.CreatePeriodAsync(new("TEST01", "Synthetic period", Day, Day.AddDays(31)), maker, default));
        var resolver = scope.ServiceProvider.GetRequiredService<IFinancialPartyResolver>();
        foreach (var type in new[] { Customer, Merchant, Partner })
            parties[type] = (await resolver.ResolveAsync("Synthetic", type, $"fixture-{type}", $"Test {type}")).Id;
        await using var command = sql.CreateCommand("SELECT code,id FROM ledger.accounts WHERE is_posting");
        await using var rows = await command.ExecuteReaderAsync();
        while (await rows.ReadAsync()) accounts.Add(rows.GetString(0), rows.GetGuid(1));
    }

    private async Task<T> Manual<T>(Func<IManualLedger, Task<T>> action)
    {
        await using var scope = services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IManualLedger>());
    }

    private static Entry[] Pair(long amount) => [new("1110", amount), new("3110", -amount)];

    private async Task<PostingResult> Post(string reference, Entry[] entries, DateOnly? date = null)
    {
        await using var scope = services.CreateAsyncScope();
        var lines = entries.Select(e => new PostingLine(accounts[e.Code], e.Signed > 0 ? "Debit" : "Credit",
            new(Math.Abs(e.Signed)), e.Party is null ? null : parties[e.Party])).ToArray();
        var result = await scope.ServiceProvider.GetRequiredService<IFinancialPostingService>().PostAsync(
            new("Synthetic", "TestPosting", reference, $"ledger-test-{reference}", date ?? Day, "IRR", "Synthetic posting", lines));
        Assert.Equal(entries.Sum(e => Math.Max(e.Signed, 0)), result.TotalDebitRial);
        Assert.Equal(result.TotalDebitRial, result.TotalCreditRial);
        return result;
    }

    private async Task<PostingResult> Reverse(Guid id, string reference)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IJournalReversalService>()
            .ReverseAsync(new("Synthetic", id, $"reverse-test-{reference}", Day.AddDays(1), "Synthetic reversal"));
    }

    public async Task DisposeAsync()
    {
        if (services is not null) await services.DisposeAsync();
        await using var pool = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(server.Connection)
            { Database = database }.ConnectionString);
        NpgsqlConnection.ClearPool(pool);
        await using var admin = new NpgsqlConnection(server.Connection);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {database} WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    private async Task<T> Scalar<T>(string query)
    {
        await using var command = sql.CreateCommand(query);
        return Assert.IsType<T>(await command.ExecuteScalarAsync());
    }

    private async Task Execute(string query)
    {
        await using var command = sql.CreateCommand(query);
        await command.ExecuteNonQueryAsync();
    }

    private async Task CheckBooks(int journals, int lines)
    {
        Assert.Equal(journals, await Scalar<long>("SELECT count(*) FROM ledger.journals"));
        Assert.Equal(journals, await Scalar<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        Assert.Equal(lines, await Scalar<long>("SELECT count(*) FROM ledger.journal_lines"));
        Assert.Equal(0, await Scalar<long>("""
            SELECT count(*) FROM (
                SELECT j.id FROM ledger.journals j LEFT JOIN ledger.journal_lines l ON j.id=l.journal_id
                WHERE j.status='Posted' GROUP BY j.id
                HAVING count(l.id)<2 OR min(amount_rial)<=0 OR bool_or(l.currency<>'IRR')
                    OR sum(CASE WHEN direction='Debit' THEN amount_rial ELSE -amount_rial END)<>0
            ) invalid
            """));
        // Compare both gross columns, including fully offset balances, in both directions.
        Assert.Equal(0, await Scalar<long>("""
            WITH expected AS (
                SELECT account_id, party_id, l.currency,
                    sum(CASE WHEN direction='Debit' THEN amount_rial ELSE 0 END) AS dr,
                    sum(CASE WHEN direction='Credit' THEN amount_rial ELSE 0 END) AS cr
                FROM ledger.journal_lines l JOIN ledger.journals j ON j.id=l.journal_id
                WHERE j.status='Posted'
                GROUP BY GROUPING SETS ((account_id,l.currency),(account_id,party_id,l.currency))
                HAVING grouping(party_id)=1 OR party_id IS NOT NULL
            ), actual AS (
                SELECT account_id,party_id,currency,total_debit,total_credit FROM ledger.balances
            ) SELECT count(*) FROM (
                (TABLE expected EXCEPT ALL TABLE actual) UNION ALL (TABLE actual EXCEPT ALL TABLE expected)
            ) differences
            """));
    }
}
