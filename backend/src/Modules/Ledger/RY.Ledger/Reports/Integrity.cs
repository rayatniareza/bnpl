using System.Text.Json;
using System.Transactions;
using Npgsql;
using NpgsqlTypes;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;

namespace RY.Ledger.Infrastructure.Reports;

internal sealed partial class ReportStore
{
    public async Task<IntegrityReport?> LatestAsync(CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(postgres);
        await db.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("select report from ledger.integrity_runs order by verified_at desc,id desc limit 1", db);
        return await cmd.ExecuteScalarAsync(ct) is string json ? JsonSerializer.Deserialize<IntegrityReport>(json) : null;
    }

    public async Task<IntegrityReport> VerifyAsync(CancellationToken ct) => (await RunAsync(false, ct)).After;

    public Task<RebuildResult> RebuildAsync(CancellationToken ct) => RunAsync(true, ct);

    private async Task<RebuildResult> RunAsync(bool rebuild, CancellationToken ct)
    {
        using var scope = new TransactionScope(TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
        IntegrityReport before, after;
        await using (var db = new NpgsqlConnection(postgres))
        {
            await db.OpenAsync(ct);
            // Acquire separately: the statement snapshot must be taken AFTER any preceding writer commits.
            await using var gate = new NpgsqlCommand("select pg_advisory_xact_lock(804004)", db);
            await gate.ExecuteNonQueryAsync(ct);
            before = after = await CheckAsync(db, ct);
            if (rebuild)
            {
                await using var repair = new NpgsqlCommand("select ledger.rebuild_balances()", db);
                await repair.ExecuteNonQueryAsync(ct);
                after = await CheckAsync(db, ct);
            }
        }
        await audit.WriteAsync("Ledger", "IntegrityVerified", "IntegrityRun", before.Id,
            before.Valid ? "Success" : "Discrepancy", rebuild ? "BeforeRebuild" : "Verification");
        if (rebuild)
            await audit.WriteAsync("Ledger", "BalancesRebuilt", "IntegrityRun", after.Id,
                after.Valid ? "Success" : "Discrepancy", "ProjectionReconstruction");
        scope.Complete();
        return new(before, after);
    }

    private async Task<IntegrityReport> CheckAsync(NpgsqlConnection db, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(IntegritySql, db);
        IntegrityReport report;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            report = new(Guid.CreateVersion7(), clock.GetUtcNow(), r.GetInt64(0), r.GetInt64(1), r.GetInt64(2),
                r.GetInt64(3), JsonSerializer.Deserialize<IntegrityDiscrepancy[]>(r.GetString(4), Rows)!);
        }
        await using var save = new NpgsqlCommand("""
            insert into ledger.integrity_runs(id,verified_at,valid,report) values (@id,@at,@valid,@report)
            """, db);
        save.Parameters.AddWithValue("id", report.Id);
        save.Parameters.AddWithValue("at", report.VerifiedAt);
        save.Parameters.AddWithValue("valid", report.Valid);
        save.Parameters.AddWithValue("report", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(report));
        await save.ExecuteNonQueryAsync(ct);
        return report;
    }

    private const string IntegritySql = """
        with posted as (select * from ledger.journals where status='Posted'),
        lines as (
            select l.*,case when direction='Debit' then amount_rial else 0 end d,
                       case when direction='Credit' then amount_rial else 0 end c
            from ledger.journal_lines l join posted j on j.id=l.journal_id
        ), journals as (
            select j.id,count(l.id) n,count(distinct l.line_number) positions,
                   coalesce(sum(d),0) d,coalesce(sum(c),0) c
            from posted j left join lines l on l.journal_id=j.id group by j.id
        ), derived as (
            select account_id,party_id,currency,sum(d) d,sum(c) c from lines
            group by grouping sets ((account_id,currency),(account_id,party_id,currency))
            having grouping(party_id)=1 or party_id is not null
        ), projections as (
            select coalesce(b.account_id,x.account_id) account_id,coalesce(b.party_id,x.party_id) party_id,
                   x.d,x.c,b.total_debit,b.total_credit
            from derived x full join ledger.balances b on b.account_id=x.account_id and b.currency=x.currency
                and b.party_id is not distinct from x.party_id
            where (x.d,x.c) is distinct from (b.total_debit,b.total_credit)
        ), controls as (
            select a.id, sum(total_debit) filter(where party_id is null) d,
                sum(total_credit) filter(where party_id is null) c,
                sum(total_debit) filter(where party_id is not null) pd,
                sum(total_credit) filter(where party_id is not null) pc
            from ledger.accounts a join ledger.balances b on b.account_id=a.id
            where a.party_policy='Required' group by a.id
        ), reversal_delta as (
            select j.id,l.account_id,l.party_id,l.currency,l.direction,l.amount_rial,1 delta
            from posted j join lines l on l.journal_id=j.id where j.reversal_of_id is not null
            union all
            select j.id,l.account_id,l.party_id,l.currency,case l.direction when 'Debit' then 'Credit' else 'Debit' end,
                   l.amount_rial,-1 from posted j join lines l on l.journal_id=j.reversal_of_id
        ), issues(code,entity_id,party_id,expected,actual) as (
            select 'journal.unbalanced',id,null::uuid,d::text,c::text from journals where d<>c
            union all select 'global.unbalanced',null,null,sum(d)::text,sum(c)::text from journals having sum(d)<>sum(c)
            union all select 'journal.lines',id,null,'AtLeastTwoDistinctLines',n::text from journals
                where n<2 or n<>positions or least(d,c)<=0 or greatest(d,c)>9223372036854775807
            union all select 'line.invalid',id,party_id,null,null from lines
                where amount_rial<=0 or direction not in ('Debit','Credit') or line_number<=0
            union all select 'line.orphan',l.id,l.party_id,null,null from ledger.journal_lines l
                left join ledger.journals j on j.id=l.journal_id where j.id is null
            union all select 'account.invalid',l.id,l.party_id,null,l.account_id::text from lines l
                left join ledger.accounts a on a.id=l.account_id where a.id is null or not a.is_posting or a.currency<>l.currency
            union all select 'party.invalid',l.id,l.party_id,a.party_policy,p.party_type from lines l
                join ledger.accounts a on a.id=l.account_id left join ledger.parties p on p.id=l.party_id
                where (a.party_policy='Required' and l.party_id is null) or
                      (l.party_id is not null and (p.id is null or a.party_policy='Prohibited' or a.party_type<>p.party_type))
            union all select 'journal.currency',id,null,'IRR',currency from posted where currency<>'IRR'
            union all select 'line.currency',id,party_id,'IRR',currency from lines where currency<>'IRR'
            union all select 'journal.period',j.id,null,null,j.period_id::text from posted j
                left join ledger.periods p on p.id=j.period_id where p.id is null or j.accounting_date<p.start_date
                    or j.accounting_date>=p.end_date_exclusive or j.posted_at>p.closed_at
            union all select 'journal.approval',id,null,null,null from posted where posted_at is null or posted_by is null
                or submitted_at is null or submitted_by is null or (source_module='Backoffice' and posted_by in (created_by,submitted_by))
            union all select 'event.duplicate',(array_agg(id order by id))[1],null,'1',count(*)::text from posted
                group by source_module,source_event_type,source_reference_id having count(*)>1
            union all select 'reversal.duplicate',reversal_of_id,null,'1',count(*)::text from posted
                where reversal_of_id is not null group by reversal_of_id having count(*)>1
            union all select 'reversal.original',r.id,null,null,r.reversal_of_id::text from posted r
                left join posted j on j.id=r.reversal_of_id where (r.journal_type='Reversal')<>(r.reversal_of_id is not null)
                    or (r.reversal_of_id is not null and (j.id is null or j.reversal_of_id is not null))
            union all select distinct 'reversal.mismatch',id,null::uuid,null::text,null::text from reversal_delta
                group by id,account_id,party_id,currency,direction,amount_rial having sum(delta)<>0
            union all select case when party_id is null then 'projection.account' else 'projection.party' end,
                account_id,party_id,d::text||'/'||c::text,total_debit::text||'/'||total_credit::text from projections
            union all select 'projection.control',id,null,d::text||'/'||c::text,pd::text||'/'||pc::text from controls
                where (d,c) is distinct from (pd,pc)
        )
        select (select count(*) from ledger.accounts),(select count(*) from posted),(select count(*) from lines),
            count(*),coalesce(json_agg(issues order by code,entity_id,party_id),'[]')::text from issues
        """;
}
