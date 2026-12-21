using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RY.Api;
using RY.Credit.Contracts;
using Xunit.Abstractions;

namespace RY.IntegrationTests;

[Collection(nameof(PostgresFixture))]
public sealed partial class CreditTests(PostgresFixture server, ITestOutputHelper output) : IAsyncLifetime
{
    private readonly string database = $"credit_{Guid.NewGuid():N}";
    private readonly CreditClock clock = new();
    private CreditHost host = null!;
    private NpgsqlDataSource sql = null!;
    private string? connection;
    private string ledgerBefore = null!;
    private readonly CreditFacts facts = new();

    private sealed class CreditClock : TimeProvider
    {
        private long ticks = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero).Ticks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void Advance(TimeSpan duration) => Interlocked.Add(ref ticks, duration.Ticks);
    }

    private sealed class CreditHost(string connection, TimeProvider clock, CreditFacts facts) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment(Environments.Development)
            .UseSetting("ConnectionStrings:Postgres", connection)
            .UseSetting("DevelopmentAuth:Enabled", "true")
            .UseSetting("Cors:Origins", "http://localhost:5173,http://localhost:5176")
            .ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(clock);
                facts.Register(services);
            });
    }

    public async Task InitializeAsync()
    {
        await using var admin = new NpgsqlConnection(server.Connection);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE {database}", admin);
        await create.ExecuteNonQueryAsync();
        connection = new NpgsqlConnectionStringBuilder(server.Connection) { Database = database }.ConnectionString;
        host = new CreditHost(connection, clock, facts);
        await ModuleRegistry.MigrateAsync(host.Services, host.Services.GetRequiredService<IHostEnvironment>(), default);
        sql = host.Services.GetRequiredService<NpgsqlDataSource>();
        ledgerBefore = await LedgerSnapshot();
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (ledgerBefore is not null)
                Assert.Equal(ledgerBefore, await LedgerSnapshot());
        }
        finally
        {
            if (host is not null) await host.DisposeAsync();
            if (connection is not null)
            {
                await using var pool = new NpgsqlConnection(connection);
                NpgsqlConnection.ClearPool(pool);
                await using var admin = new NpgsqlConnection(server.Connection);
                await admin.OpenAsync();
                await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {database} WITH (FORCE)", admin);
                await drop.ExecuteNonQueryAsync();
            }
        }
    }

    private async Task<T> InScope<TService, T>(Func<TService, Task<T>> run) where TService : notnull
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private async Task<T> Scalar<T>(string query, params object[] values)
    {
        await using var command = sql.CreateCommand(query);
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue($"p{i}", values[i]);
        return Assert.IsType<T>(await command.ExecuteScalarAsync());
    }

    private Task<string> LedgerSnapshot() => Scalar<string>("""
        SELECT jsonb_build_object(
          'journals', (SELECT coalesce(jsonb_agg(to_jsonb(j) ORDER BY j.id), '[]'::jsonb) FROM ledger.journals j),
          'lines', (SELECT coalesce(jsonb_agg(to_jsonb(l) ORDER BY l.id), '[]'::jsonb) FROM ledger.journal_lines l),
          'balances', (SELECT coalesce(jsonb_agg(to_jsonb(b) ORDER BY to_jsonb(b)), '[]'::jsonb) FROM ledger.balances b)
        )::text
        """);

    private Task<string> CapacitySnapshot() => Scalar<string>("""
        SELECT jsonb_build_array(
          (SELECT jsonb_agg(to_jsonb(f) ORDER BY id) FROM credit.facilities f),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY id) FROM credit.reservations r),
          (SELECT jsonb_agg(to_jsonb(d) ORDER BY id) FROM credit.draws d),
          (SELECT jsonb_agg(to_jsonb(m) ORDER BY facility_id, sequence_number) FROM credit.movements m),
          (SELECT jsonb_agg(to_jsonb(o) ORDER BY scope, idempotency_key) FROM credit.operations o)
        )::text
        """);

    private async Task History(FacilityView facility, int count)
    {
        var current = Assert.IsType<FacilityView>(await ReadFacility(facility));
        await using var query = sql.CreateCommand("""
            SELECT sequence_number, movement_type, amount_rial,
                   previous_limit_rial, previous_utilized_rial, previous_reserved_rial, previous_blocked_rial,
                   previous_consumed_rial, previous_status,
                   new_limit_rial, new_utilized_rial, new_reserved_rial, new_blocked_rial, new_consumed_rial, new_status
            FROM credit.movements WHERE facility_id=@id ORDER BY sequence_number
            """);
        query.Parameters.AddWithValue("id", facility.Id);
        await using var rows = await query.ExecuteReaderAsync();
        long sequence = 0;
        CreditPosition? previous = null;
        while (await rows.ReadAsync())
        {
            Assert.Equal(++sequence, rows.GetInt64(0));
            var before = ReadPosition(rows, 3);
            if (previous is not null) Assert.Equal(previous, before);
            previous = ReadPosition(rows, 9);
            output.WriteLine($"Movement {sequence}: {rows.GetString(1)} {rows.GetInt64(2)} IRR; {before} -> {previous}");
        }
        Assert.Equal(count, sequence);
        Assert.Equal(CurrentPosition(current), previous);
    }

    private static CreditPosition ReadPosition(NpgsqlDataReader row, int i) => new(
        Rial(row.GetInt64(i)), Rial(row.GetInt64(i + 1)), Rial(row.GetInt64(i + 2)),
        Rial(row.GetInt64(i + 3)), Rial(row.GetInt64(i + 4)),
        new[] { "", "Active", "Frozen", "Suspended", "Expired", "Closed", "PendingActivation" }[row.GetInt32(i + 5)]);

    private static async Task<T[]> Race<T>(int count, Func<int, Task<T>> run)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var operations = Enumerable.Range(0, count).Select(async index =>
        {
            await start.Task;
            return await run(index);
        }).ToArray();
        start.SetResult();
        return await Task.WhenAll(operations);
    }
}
