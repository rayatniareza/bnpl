using System.Transactions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RY.Audit.Contracts;
using RY.Ledger.Application;
using RY.Ledger.Contracts;

namespace RY.Ledger.Infrastructure;

internal sealed partial class LedgerEngine(string postgres, IAuditWriter audit, TimeProvider clock,
    ILedgerIntegrityService integrity, IHttpContextAccessor http, IHostEnvironment? environment = null)
    : IManualLedger, IFinancialPostingService, IJournalReversalService, IFinancialPartyResolver,
      ILedgerAccountQueryService, IFinancialPeriodQueryService, IOperatingCashGuard
{
    private static readonly Operator SystemActor = new(Guid.Empty, "System", false);

    private void Trusted(string module)
    {
        if (http.HttpContext is not null || !(module is "Orders" or "Payments" or "Credit" or "Settlement" or
            "Treasury" or "Reconciliation" or "Lending" or "Collections" ||
            module == "Synthetic" && environment?.IsDevelopment() == true))
            throw new LedgerException("ledger.untrusted_source", 403);
    }

    // Each command returns its connection to the ambient transaction before the next module opens one.
    private async Task<T> Mutate<T>(Operator actor, CancellationToken ct, Func<Task<T>> work)
    {
        if (actor.Id == Guid.Empty && !ReferenceEquals(actor, SystemActor)) throw new LedgerException("ledger.actor", 403);
        using var tx = new TransactionScope(TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TransactionManager.DefaultTimeout },
            TransactionScopeAsyncFlowOption.Enabled);
        try
        {
            await AcquireWriteLock(ct);
            var result = await work();
            ct.ThrowIfCancellationRequested();
            tx.Complete();
            return result;
        }
        catch (PostgresException e) when (e.SqlState is "23505" or "23P01" or "23503" or "23514")
        {
            throw new LedgerException("ledger.conflict", 409);
        }
        catch (PostgresException e) when (e.SqlState == "22003") { throw new LedgerException("ledger.overflow"); }
    }

    private async Task AcquireWriteLock(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        // Queued writers share the transaction deadline. Reserve five seconds for execution and commit.
        await using var command = new NpgsqlCommand("select pg_advisory_xact_lock(804004)", connection)
        {
            CommandTimeout = 55
        };
        await command.ExecuteNonQueryAsync(ct);
    }

    private Task Audit(Operator actor, string action, string type, Guid id, string? reason = null) =>
        audit.WriteAsync("Ledger", action, type, id, reasonCode: reason, actorId: actor.Id);

    private static string Text(string? value, int max = 200)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Contains('\0'))
            throw new LedgerException("ledger.invalid_text");
        return value.Trim();
    }

    private static string? Optional(string? value, int max = 200) => string.IsNullOrWhiteSpace(value) ? null : Text(value, max);
    private static string Code(string value)
    {
        var code = Text(value, 32);
        if (!code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) throw new LedgerException("ledger.code");
        return code;
    }

    private static void Version(int? expected, int actual)
    {
        if (expected != actual) throw new LedgerException("ledger.version", 409);
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object?[] values)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
        return command;
    }

    private async Task Execute(CancellationToken ct, string sql, params object?[] values)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        await using var command = Command(connection, sql, values);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<T[]> Read<T>(CancellationToken ct, Func<NpgsqlDataReader, T> map, string sql, params object?[] values)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        await using var command = Command(connection, sql, values);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<T>();
        while (await reader.ReadAsync(ct)) items.Add(map(reader));
        return items.ToArray();
    }

    private static T? NullableField<T>(NpgsqlDataReader r, int index) where T : struct =>
        r.IsDBNull(index) ? null : r.GetFieldValue<T>(index);
    private static string? StringField(NpgsqlDataReader r, int index) => r.IsDBNull(index) ? null : r.GetString(index);
    private static LedgerException Missing() => new("ledger.not_found", 404);
}
