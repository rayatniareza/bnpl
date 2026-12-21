using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using RY.Audit.Contracts;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;

namespace RY.Ledger.Infrastructure.Reports;

internal sealed partial class ReportStore(string postgres, TimeProvider clock, IAuditWriter audit)
    : IReportReader, IFinancialBalanceQueryService, ILedgerIntegrityService
{
    private static readonly JsonSerializerOptions Rows = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static void Add(NpgsqlCommand cmd, string key, NpgsqlDbType type, object? value) =>
        cmd.Parameters.Add(key, type).Value = value ?? DBNull.Value;

    public async Task<FinancialBalance?> GetAsync(Guid? accountId, Guid? partyId, DateOnly? asOf, CancellationToken ct)
    {
        if (accountId is null && partyId is null) throw new ArgumentException("Supply an account or party.");
        const string current = """
            select sum(total_debit) d, sum(total_credit) c from ledger.balances
            where currency='IRR' and (@account is null or account_id=@account)
              and (party_id=@party or (@party is null and party_id is null))
            """;
        const string historical = """
            select sum(amount_rial) filter(where direction='Debit') d,
                   sum(amount_rial) filter(where direction='Credit') c
            from ledger.journal_lines l join ledger.journals j on j.id=l.journal_id
            where j.status='Posted' and j.accounting_date<=@asof and l.currency='IRR'
              and (@account is null or l.account_id=@account) and (@party is null or l.party_id=@party)
            """;
        await using var db = new NpgsqlConnection(postgres);
        await db.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand($"""
            with totals as ({(asOf.HasValue ? historical : current)}),
            amounts as (select coalesce(d,0) d, coalesce(c,0) c from totals)
            select d::text,c::text,(d-c)::text,a.normal_balance,
                   (case when a.normal_balance='Credit' then c-d else d-c end)::text
            from amounts left join ledger.accounts a on a.id=@account
            where (@account is null or a.id is not null)
              and (@party is null or exists(select from ledger.parties where id=@party))
            """, db);
        Add(cmd, "account", NpgsqlDbType.Uuid, accountId);
        Add(cmd, "party", NpgsqlDbType.Uuid, partyId);
        if (asOf.HasValue) Add(cmd, "asof", NpgsqlDbType.Date, asOf);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(accountId, partyId, asOf, r.GetString(0), r.GetString(1), r.GetString(2),
            r.IsDBNull(3) ? null : r.GetString(3), r.GetString(4)) : null;
    }

    public async Task<Dashboard> DashboardAsync(CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(postgres);
        await db.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            with totals as (
                select coalesce(sum(amount_rial) filter(where direction='Debit'),0) d,
                       coalesce(sum(amount_rial) filter(where direction='Credit'),0) c
                from ledger.journal_lines l join ledger.journals j on j.id=l.journal_id where j.status='Posted'
            )
            select (select count(*) from ledger.accounts), (select count(*) from ledger.journals where status='Posted'),
                (select count(*) from ledger.journals where status='PendingApproval'),d::text,c::text,(d-c)::text,
                (select status from ledger.periods where start_date<=@today and @today<end_date_exclusive),
                latest.verified_at,latest.valid
            from totals left join (select * from ledger.integrity_runs order by verified_at desc,id desc limit 1) latest on true
            """, db);
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));
        Add(cmd, "today", NpgsqlDbType.Date, DateOnly.FromDateTime(local.Date));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), r.GetString(3), r.GetString(4), r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateTimeOffset>(7),
            r.IsDBNull(8) ? null : r.GetBoolean(8));
    }

    public async Task<ReportPage> ReadAsync(ReportKind kind, ReportFilter filter, bool export, CancellationToken ct)
    {
        var size = export ? IReportReader.ExportLimit : filter.PageSize;
        var page = export ? 1 : filter.Page;
        await using var db = new NpgsqlConnection(postgres);
        await db.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(ReportSql.Build(kind, filter), db);
        Add(cmd, "start", NpgsqlDbType.Date, filter.From);
        Add(cmd, "finish", NpgsqlDbType.Date, filter.To);
        Add(cmd, "account", NpgsqlDbType.Uuid, filter.AccountId);
        Add(cmd, "party", NpgsqlDbType.Uuid, filter.PartyId);
        Add(cmd, "search", NpgsqlDbType.Text, filter.Search?.Trim());
        Add(cmd, "status", NpgsqlDbType.Text, filter.Status);
        Add(cmd, "kind", NpgsqlDbType.Text, filter.JournalType);
        Add(cmd, "reversals", NpgsqlDbType.Boolean, filter.ReversalsOnly);
        Add(cmd, "skip", NpgsqlDbType.Bigint, (page - 1L) * size);
        Add(cmd, "take", NpgsqlDbType.Integer, size);
        Add(cmd, "export", NpgsqlDbType.Boolean, export);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        List<ReportRow> rows = [];
        var result = new ReportPage(rows, r.GetInt64(0), page, size, r.GetString(1), r.GetString(2), r.GetString(3),
            r.GetString(4), r.GetString(5), r.GetBoolean(6), r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10));
        do
        {
            if (!r.IsDBNull(11)) rows.Add(JsonSerializer.Deserialize<ReportRow>(r.GetString(11), Rows)!);
        } while (await r.ReadAsync(ct));
        return result;
    }
}
