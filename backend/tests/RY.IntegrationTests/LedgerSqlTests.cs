using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RY.Ledger;

namespace RY.IntegrationTests;

[Collection(nameof(PostgresFixture))]
public sealed class LedgerSqlTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Restricted_writer_can_finalize_once_but_cannot_rewrite_or_forge_financial_effects()
    {
        var db = new NpgsqlConnectionStringBuilder(fixture.Connection) { Database = $"sql_{Guid.NewGuid():N}" };
        await using var admin = new NpgsqlConnection(fixture.Connection);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE {db.Database}", admin);
        await create.ExecuteNonQueryAsync();
        var services = new ServiceCollection();
        LedgerModule.Register(services, db.ConnectionString);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await LedgerModule.MigrateAsync(scope.ServiceProvider, default);
        await LedgerModule.MigrateAsync(scope.ServiceProvider, default);
        await using var connection = new NpgsqlConnection(db.ConnectionString);
        await connection.OpenAsync();

        async Task<object?> Run(string sql)
        {
            await using var cmd = new NpgsqlCommand(sql, connection);
            return await cmd.ExecuteScalarAsync();
        }

        async Task Reject(string sql, string state = PostgresErrorCodes.CheckViolation)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => Run(sql));
            Assert.Equal(state, error.SqlState);
        }

        Assert.Equal(40L, await Run("SELECT count(*) FROM ledger.accounts WHERE is_system"));
        Assert.Equal("Asset:Credit", await Run("SELECT account_type || ':' || normal_balance FROM ledger.accounts WHERE code='1320'"));
        await Run("""
            INSERT INTO ledger.periods(id,code,display_name,start_date,end_date_exclusive,status,opened_at,opened_by)
            VALUES(gen_random_uuid(),'P','Test','2026-01-01','2027-01-01','Open',now(),gen_random_uuid());
            INSERT INTO ledger.parties VALUES(gen_random_uuid(),'Customer','Synthetic','test','Test','Active',now());
            CREATE ROLE ledger_sql_writer NOLOGIN;
            GRANT USAGE ON SCHEMA ledger TO ledger_sql_writer;
            GRANT SELECT ON ALL TABLES IN SCHEMA ledger TO ledger_sql_writer;
            GRANT USAGE ON SEQUENCE ledger.journal_numbers TO ledger_sql_writer;
            GRANT INSERT, UPDATE, DELETE ON ledger.journals, ledger.journal_lines TO ledger_sql_writer;
            SET ROLE ledger_sql_writer;
            """);
        Assert.Equal(false, await Run("SELECT rolsuper FROM pg_roles WHERE rolname=current_user"));
        Assert.Equal(false, await Run("SELECT has_table_privilege('ledger.balances','UPDATE')"));
        const string draft = """
            INSERT INTO ledger.journals(id,journal_type,status,accounting_date,period_id,description,currency,
                source_module,source_event_type,source_reference_id,correlation_id,created_at,created_by)
            SELECT gen_random_uuid(),'Standard','Draft','2026-03-01',id,'Test','IRR','Backoffice','Test',
                'first','correlation',now(),gen_random_uuid() FROM ledger.periods
            """;
        const string submit = """
            UPDATE ledger.journals SET status='PendingApproval',submitted_by=created_by,submitted_at=now()
            WHERE status='Draft'
            """;
        const string post = """
            UPDATE ledger.journals SET status='Posted',posted_by=gen_random_uuid(),posted_at=now()
            WHERE status='PendingApproval'
            """;
        const string credit = """
            INSERT INTO ledger.journal_lines(id,journal_id,line_number,account_id,direction,amount_rial,currency)
            SELECT gen_random_uuid(),j.id,2,a.id,'Credit',50,'IRR' FROM ledger.journals j,ledger.accounts a WHERE code='3110'
            """;
        await Reject(draft.Replace("'Draft'", "'Posted'"));
        await Run(draft);
        await Reject(post.Replace("'PendingApproval'", "'Draft'"));
        await Reject(credit.Replace(",50,", ",0,"));
        await Reject(credit.Replace("'IRR'", "'USD'"));
        await Reject(credit.Replace("'Credit'", "'Other'"));
        await Run(credit);
        await Reject(credit, PostgresErrorCodes.UniqueViolation);
        await Reject(submit);
        await Run("""
            INSERT INTO ledger.journal_lines(id,journal_id,line_number,account_id,direction,amount_rial,currency)
            SELECT gen_random_uuid(),j.id,1,a.id,'Debit',50,'IRR' FROM ledger.journals j,ledger.accounts a WHERE code='1210'
            """);
        await Reject(submit);
        await Run("UPDATE ledger.journal_lines SET party_id=(SELECT id FROM ledger.parties) WHERE line_number=1");
        await Run(submit);
        await Reject("UPDATE ledger.journals SET description='tampered'");
        await Reject("DELETE FROM ledger.journal_lines");
        await Reject(post.Replace("posted_by=gen_random_uuid()", "posted_by=created_by"));
        Assert.Equal(0L, await Run("SELECT count(*) FROM ledger.balances"));
        await Run(post);
        Assert.Equal(3L, await Run("SELECT count(*) FROM ledger.balances"));
        Assert.Equal(50m, await Run("SELECT total_debit FROM ledger.balances WHERE party_id IS NOT NULL"));
        Assert.Equal(50m, await Run("SELECT sum(total_debit) FROM ledger.balances WHERE party_id IS NULL"));
        await Reject(credit.Replace(",2,", ",3,"));
        await Reject("UPDATE ledger.journal_lines SET amount_rial=1");
        await Reject("DELETE FROM ledger.journal_lines");
        await Reject("UPDATE ledger.journals SET status='Draft'");
        await Reject("DELETE FROM ledger.journals");
        await Reject("TRUNCATE ledger.journal_lines", PostgresErrorCodes.InsufficientPrivilege);
        await Reject("SELECT ledger.rebuild_balances()", PostgresErrorCodes.InsufficientPrivilege);
        await Run("""
            RESET ROLE;
            GRANT INSERT, UPDATE, DELETE ON ledger.balances TO ledger_sql_writer;
            SET ROLE ledger_sql_writer;
            SET ledger.rebuilding='on';
            """);
        await Reject("UPDATE ledger.balances SET total_debit=0", PostgresErrorCodes.InsufficientPrivilege);
        await Reject("DELETE FROM ledger.balances", PostgresErrorCodes.InsufficientPrivilege);
        await Reject("INSERT INTO ledger.balances SELECT * FROM ledger.balances", PostgresErrorCodes.InsufficientPrivilege);
        await Run("""
            INSERT INTO ledger.journals(id,journal_type,status,accounting_date,period_id,description,currency,
                source_module,source_event_type,source_reference_id,correlation_id,created_at,created_by,reversal_of_id)
            SELECT gen_random_uuid(),'Reversal','Draft',accounting_date,period_id,'Correction','IRR','Backoffice',
                'Reverse','second',correlation_id,now(),gen_random_uuid(),id FROM ledger.journals;
            INSERT INTO ledger.journal_lines(id,journal_id,line_number,account_id,party_id,direction,amount_rial,currency)
            SELECT gen_random_uuid(),j.id,l.line_number,l.account_id,l.party_id,l.direction,l.amount_rial,l.currency
            FROM ledger.journals j JOIN ledger.journal_lines l ON j.reversal_of_id=l.journal_id;
            """);
        await Reject(submit);
        await Run("""
            UPDATE ledger.journal_lines SET direction=CASE direction WHEN 'Credit' THEN 'Debit' ELSE 'Credit' END
            WHERE journal_id=(SELECT id FROM ledger.journals WHERE status='Draft')
            """);
        await Run(submit);
        await Run(post);
        Assert.Equal(3L, await Run("SELECT count(*) FROM ledger.balances WHERE total_debit=50 AND total_credit=50"));
        await Run("RESET ROLE; RESET ledger.rebuilding; SELECT ledger.rebuild_balances()");
        Assert.Equal(3L, await Run("SELECT count(*) FROM ledger.balances WHERE total_debit=50 AND total_credit=50"));
    }
}
