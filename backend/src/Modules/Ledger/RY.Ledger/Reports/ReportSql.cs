using RY.Ledger.Application.Reports;

namespace RY.Ledger.Infrastructure.Reports;

internal static class ReportSql
{
    // The unpaged relation feeds both totals and rows in one statement snapshot. Only fixed
    // SQL fragments are interpolated; every user value is bound, including the search text.
    internal static string Build(ReportKind kind, ReportFilter filter)
    {
        var (source, order, opening) = kind switch
        {
            ReportKind.TrialBalance => (Trial, "account_code, account_id", "sum(opening)"),
            ReportKind.GeneralLedger or ReportKind.PartyStatement =>
                (Movements, MovementOrder, "(select balance from initial)"),
            _ => (Register(kind == ReportKind.JournalList), JournalOrder(filter), "0::numeric")
        };
        var split = kind == ReportKind.TrialBalance
            ? "coalesce(sum(greatest(opening,0)),0) od, coalesce(sum(greatest(opening+d-c,0)),0) cd"
            : $"greatest({opening},0) od, greatest({opening}+coalesce(sum(d-c),0),0) cd";
        return $"""
            with {source}, totals as (
                select count(*) n,coalesce({opening},0) o,coalesce(sum(d),0) d,coalesce(sum(c),0) c,{split}
                from entries
            ), page as (
                select entries.*,d::text debit_rial,c::text credit_rial,row_number() over(order by {order}) seq
                from entries where not @export or (select n from totals)<=@take
                order by {order} limit @take offset @skip
            )
            select t.n,t.o::text,t.d::text,t.c::text,(t.o+t.d-t.c)::text,(t.d-t.c)::text,
                   (t.o=0 and t.d=t.c),t.od::text,(t.od-t.o)::text,t.cd::text,(t.cd-t.o-t.d+t.c)::text,
                   row_to_json(page)::text
            from totals t left join page on true order by page.seq
            """;
    }

    private static string JournalOrder(ReportFilter filter)
    {
        var column = filter.Sort switch { "number" => "journal_number", "posted" => "posted_at", _ => "accounting_date" };
        var direction = filter.Descending ? "desc" : "asc";
        return $"{column} {direction} nulls last, created_at {direction}, journal_id {direction}";
    }

    private const string JournalColumns = """
        j.id journal_id,j.journal_number,j.journal_type,j.status,j.accounting_date,j.posted_at,
        j.source_module,j.source_event_type,j.source_reference_id,j.external_reference,j.reversal_of_id,
        (select r.id from ledger.journals r where r.reversal_of_id=j.id and r.status='Posted') reversal_id
        """;

    private const string Search = """
        (coalesce(@search,'')='' or strpos(lower(concat_ws(' ',j.journal_number,j.description,j.source_module,
         j.source_reference_id,j.external_reference,l.description,l.business_reference_id,a.code,a.name)),lower(@search))>0)
        """;

    // A matched line selects its whole journal. Filtering on one account must not remove the other side.
    private static string Register(bool all) => $"""
        entries as (
            select {JournalColumns},j.description,j.version,j.created_by,j.created_at,
                coalesce(sum(l.amount_rial) filter(where l.direction='Debit'),0) d,
                coalesce(sum(l.amount_rial) filter(where l.direction='Credit'),0) c
            from ledger.journals j left join ledger.journal_lines l on l.journal_id=j.id
            left join ledger.accounts a on a.id=l.account_id
            where {(all ? "true" : "j.status='Posted'")} and (@status is null or j.status=@status)
              and (@kind is null or j.journal_type=@kind) and (not @reversals or j.reversal_of_id is not null)
              and (@start is null or j.accounting_date>=@start) and (@finish is null or j.accounting_date<=@finish)
            group by j.id having bool_or((@account is null or l.account_id=@account)
                and (@party is null or l.party_id=@party) and {Search})
        )
        """;

    private const string MovementOrder = "accounting_date,posted_at,journal_id,line_number";
    private const string Movements = $"""
        activity as (
            select {JournalColumns},coalesce(l.description,j.description) description,
                l.line_number,l.account_id,a.code account_code,a.name account_name,l.party_id,
                l.business_reference_id,l.business_reference_type,
                case when l.direction='Debit' then l.amount_rial else 0 end d,
                case when l.direction='Credit' then l.amount_rial else 0 end c
            from ledger.journal_lines l join ledger.journals j on j.id=l.journal_id
            join ledger.accounts a on a.id=l.account_id
            where j.status='Posted' and (@finish is null or j.accounting_date<=@finish)
              and (@account is null or l.account_id=@account) and (@party is null or l.party_id=@party) and {Search}
        ), initial as (
            select coalesce(sum(d-c),0) balance from activity where accounting_date<@start
        ), entries as (
            select activity.*, (balance+sum(d-c) over(order by {MovementOrder} rows unbounded preceding))::text running_rial
            from activity cross join initial where @start is null or accounting_date>=@start
        )
        """;

    // Group direct postings exactly once. Split net opening and closing amounts per account
    // before summing the columns; never split a net across the entire chart.
    private const string Trial = """
        movement as (
            select l.account_id,
                coalesce(sum(case when l.direction='Debit' then l.amount_rial else -l.amount_rial end)
                    filter(where j.accounting_date<@start),0) opening,
                coalesce(sum(l.amount_rial) filter(where l.direction='Debit' and (@start is null or j.accounting_date>=@start)),0) d,
                coalesce(sum(l.amount_rial) filter(where l.direction='Credit' and (@start is null or j.accounting_date>=@start)),0) c
            from ledger.journal_lines l join ledger.journals j on j.id=l.journal_id
            where j.status='Posted' and (@finish is null or j.accounting_date<=@finish)
              and (@account is null or l.account_id=@account) and (@party is null or l.party_id=@party)
            group by l.account_id
        ), entries as (
            select m.*,a.code account_code,a.name account_name,
                greatest(opening,0)::text opening_debit_rial,greatest(-opening,0)::text opening_credit_rial,
                greatest(opening+d-c,0)::text closing_debit_rial,greatest(c-d-opening,0)::text closing_credit_rial
            from movement m join ledger.accounts a on a.id=m.account_id
            where coalesce(@search,'')='' or strpos(lower(concat_ws(' ',a.code,a.name)),lower(@search))>0
        )
        """;
}
