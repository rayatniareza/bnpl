using Npgsql;
using RY.Ledger.Application;
using RY.Ledger.Contracts;
using RY.Ledger.Domain;

namespace RY.Ledger.Infrastructure;

internal sealed partial class LedgerEngine
{
    private const string Accounts = """
        select id,code,name,description,account_type,normal_balance,parent_id,level,is_posting,is_system,
               status,currency,party_policy,party_type,created_at,updated_at,version from ledger.accounts
        """;
    private const string Parties = "select id,party_type,source_module,external_reference_id,display_reference,status,created_at from ledger.parties";
    private const string Periods = "select id,code,display_name,start_date,end_date_exclusive,status,opened_at,opened_by,closed_at,closed_by,version from ledger.periods";

    private static AccountView Account(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2),
        StringField(r, 3), r.GetString(4), r.GetString(5), NullableField<Guid>(r, 6), r.GetInt32(7),
        r.GetBoolean(8), r.GetBoolean(9), r.GetString(10), r.GetString(11), r.GetString(12), StringField(r, 13),
        r.GetFieldValue<DateTimeOffset>(14), r.GetFieldValue<DateTimeOffset>(15), r.GetInt32(16));
    private static PartyView Party(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2),
        r.GetString(3), r.GetString(4), r.GetString(5), r.GetFieldValue<DateTimeOffset>(6));
    private static PeriodView Period(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2),
        r.GetFieldValue<DateOnly>(3), r.GetFieldValue<DateOnly>(4), r.GetString(5), r.GetFieldValue<DateTimeOffset>(6),
        r.GetGuid(7), NullableField<DateTimeOffset>(r, 8), NullableField<Guid>(r, 9), r.GetInt32(10));

    private async Task<LedgerPage<T>> Page<T>(LedgerFilter filter, CancellationToken ct, Func<NpgsqlDataReader,T> map,
        string query, string order, params object?[] other)
    {
        if (filter.Page < 1 || filter.PageSize is < 1 or > 100) throw new LedgerException("ledger.page");
        object?[] args = [Optional(filter.Search) ?? "", Optional(filter.Status), .. other];
        var total = (await Read(ct, r => r.GetInt64(0), $"select count(*) from ({query}) q", args)).Single();
        var rows = await Read(ct, map, $"{query} order by {order} limit ${args.Length + 1} offset ${args.Length + 2}",
            [.. args, filter.PageSize, (filter.Page - 1L) * filter.PageSize]);
        return new(rows, total, filter.Page, filter.PageSize);
    }

    public Task<LedgerPage<AccountView>> AccountsAsync(LedgerFilter f, CancellationToken ct) => Page(f, ct, Account,
        Accounts + " where strpos(lower(code||' '||name),lower($1))>0 and ($2::text is null or status=$2)" +
        " and ($3::bool is null or is_posting=$3) and ($4::text is null or account_type=$4)", "code", f.IsPosting, f.AccountType);
    public Task<LedgerPage<PartyView>> PartiesAsync(LedgerFilter f, CancellationToken ct) => Page(f, ct, Party,
        Parties + " where strpos(lower(display_reference||' '||external_reference_id),lower($1))>0" +
        " and ($2::text is null or status=$2) and ($3::text is null or party_type=$3)", "display_reference,id", f.PartyType);
    public Task<LedgerPage<PeriodView>> PeriodsAsync(LedgerFilter f, CancellationToken ct) => Page(f, ct, Period,
        Periods + " where strpos(lower(code||' '||display_name),lower($1))>0 and ($2::text is null or status=$2)", "start_date desc");

    public async Task<AccountView> AccountAsync(Guid id, CancellationToken ct) =>
        (await Read(ct, Account, Accounts + " where id=$1", id)).SingleOrDefault() ?? throw Missing();
    public async Task<PartyView> PartyAsync(Guid id, CancellationToken ct) =>
        (await Read(ct, Party, Parties + " where id=$1", id)).SingleOrDefault() ?? throw Missing();
    public async Task<PeriodView> PeriodAsync(Guid id, CancellationToken ct) =>
        (await Read(ct, Period, Periods + " where id=$1", id)).SingleOrDefault() ?? throw Missing();
    public async Task<AccountView?> FindAsync(string code, CancellationToken ct) =>
        (await Read(ct, Account, Accounts + " where code=$1", Code(code))).SingleOrDefault();
    public async Task<PeriodView?> FindAsync(DateOnly date, CancellationToken ct) =>
        (await Read(ct, Period, Periods + " where start_date <= $1 and end_date_exclusive > $1", date)).SingleOrDefault();

    public Task<AccountChange[]> AccountHistoryAsync(Guid id, CancellationToken ct) => Read(ct,
        r => new AccountChange(r.GetInt32(0), r.GetString(1), StringField(r, 2), r.GetString(3),
            r.GetFieldValue<DateTimeOffset>(4), r.GetGuid(5), StringField(r, 6)),
        "select version,name,description,status,changed_at,changed_by,reason from ledger.account_history where account_id=$1 order by version", id);

    private async Task<AccountView> RecordAccount(Guid id, Operator actor, string? reason, CancellationToken ct)
    {
        await Execute(ct, """
            insert into ledger.account_history(account_id,version,name,description,status,changed_at,changed_by,reason)
            select id,version,name,description,status,updated_at,$2,$3 from ledger.accounts where id=$1
            """, id, actor.Id, reason);
        await Audit(actor, reason == null ? "AccountCreated" : "AccountUpdated", "Account", id);
        return await AccountAsync(id, ct);
    }

    public Task<AccountView> CreateAccountAsync(AccountInput input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        if (input.Currency != "IRR" || input.AccountType is not ("Asset" or "Liability" or "Equity" or "Expense" or "Revenue") ||
            input.NormalBalance is not ("Debit" or "Credit") || input.PartyPolicy is not ("Optional" or "Required" or "Prohibited") ||
            input.PartyType != null && (input.PartyPolicy == "Prohibited" || !AccountingRules.PartyType(input.PartyType)))
            throw new LedgerException("ledger.invalid_account");
        var id = Guid.NewGuid();
        var ancestors = new List<AccountView>();
        for (var parent = input.ParentId; parent.HasValue; parent = ancestors[^1].ParentId)
        {
            ancestors.Add(await AccountAsync(parent.Value, ct));
            AccountingRules.Level(id, input.AccountType, ancestors);
        }
        await Execute(ct, """
            insert into ledger.accounts(id,code,name,description,account_type,normal_balance,parent_id,level,is_posting,
                is_system,status,currency,party_policy,party_type,created_at,updated_at)
            values($1,$2,$3,$4,$5,$6,$7,$8,$9,false,'Active','IRR',$10,$11,$12,$12)
            """, id, Code(input.Code), Text(input.Name), Optional(input.Description, 1000), input.AccountType,
            input.NormalBalance, input.ParentId, ancestors.Count + 1, input.IsPosting, input.PartyPolicy, input.PartyType, clock.GetUtcNow());
        return await RecordAccount(id, actor, null, ct);
    });

    public Task<AccountView> EditAccountAsync(Guid id, AccountEdit input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        var account = await AccountAsync(id, ct);
        Version(input.Version, account.Version);
        if (input.Status is not ("Active" or "Suspended" or "Inactive")) throw new LedgerException("ledger.account_status");
        var reason = Text(input.Reason, 1000);
        await Execute(ct, "update ledger.accounts set name=$2,description=$3,status=$4,updated_at=$5,version=version+1 where id=$1",
            id, Text(input.Name), Optional(input.Description, 1000), input.Status, clock.GetUtcNow());
        return await RecordAccount(id, actor, reason, ct);
    });

    public Task<PartyView> CreatePartyAsync(PartyInput input, Operator actor, CancellationToken ct) =>
        ResolveParty("Backoffice", input, actor, ct);

    public Task<PartyView> ResolveAsync(string sourceModule, string partyType, string externalReferenceId,
        string displayReference, CancellationToken ct)
    {
        Trusted(sourceModule);
        return ResolveParty(sourceModule, new(partyType, externalReferenceId, displayReference), SystemActor, ct);
    }

    private Task<PartyView> ResolveParty(string source, PartyInput input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        if (!AccountingRules.PartyType(input.PartyType)) throw new LedgerException("ledger.party_type");
        var reference = Text(input.ExternalReferenceId);
        var display = Text(input.DisplayReference);
        var existing = (await Read(ct, Party, Parties + " where source_module=$1 and external_reference_id=$2", source, reference)).SingleOrDefault();
        if (existing != null)
        {
            if (existing.PartyType != input.PartyType) throw new LedgerException("ledger.party_conflict", 409);
            return existing;
        }
        var id = Guid.NewGuid();
        await Execute(ct, """
            insert into ledger.parties(id,party_type,source_module,external_reference_id,display_reference,status,created_at)
            values($1,$2,$3,$4,$5,'Active',$6)
            """, id, input.PartyType, source, reference, display, clock.GetUtcNow());
        await Audit(actor, "PartyCreated", "Party", id);
        return await PartyAsync(id, ct);
    });

    public Task<PeriodView> CreatePeriodAsync(PeriodInput input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        if (input.StartDate == default || input.StartDate >= input.EndDateExclusive || input.EndDateExclusive == DateOnly.MaxValue)
            throw new LedgerException("ledger.invalid_dates");
        var id = Guid.NewGuid();
        await Execute(ct, """
            insert into ledger.periods(id,code,display_name,start_date,end_date_exclusive,status,opened_at,opened_by)
            values($1,$2,$3,$4,$5,'Open',$6,$7)
            """, id, Code(input.Code), Text(input.DisplayName), input.StartDate, input.EndDateExclusive, clock.GetUtcNow(), actor.Id);
        await Audit(actor, "PeriodCreated", "Period", id);
        return await PeriodAsync(id, ct);
    });

    public Task<PeriodView> ClosePeriodAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct) => Mutate(actor, ct, async () =>
    {
        var period = await PeriodAsync(id, ct);
        Version(input.Version, period.Version);
        AccountingRules.CheckPeriod(period, period.StartDate);
        if (!(await integrity.VerifyAsync(ct)).Valid) throw new LedgerException("ledger.integrity_failed", 409);
        await Execute(ct, "update ledger.periods set status='Closed',closed_at=$2,closed_by=$3,version=version+1 where id=$1",
            id, clock.GetUtcNow(), actor.Id);
        await Audit(actor, "PeriodClosed", "Period", id, "IntegrityVerified");
        return await PeriodAsync(id, ct);
    });
}
