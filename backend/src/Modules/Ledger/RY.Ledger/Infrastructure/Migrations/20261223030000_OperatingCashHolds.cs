using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Ledger.Infrastructure.Migrations;

[DbContext(typeof(LedgerDbContext))]
[Migration("20261223030000_OperatingCashHolds")]
internal sealed class OperatingCashHolds : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        create table ledger.operating_cash_holds (
            source text not null check(source in ('Orders','Settlement','Treasury')),
            reference text not null,
            amount_rial bigint not null check(amount_rial>0),
            state text not null check(state in ('Active','Consumed','Released')),
            created_at timestamptz not null,
            finished_at timestamptz,
            journal_id uuid unique references ledger.journals(id),
            primary key(source,reference),
            check((finished_at is null)=(state='Active')),
            check((journal_id is not null)=(state='Consumed'))
        );
        create index ix_cash_holds_active on ledger.operating_cash_holds(amount_rial) where state='Active';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException("Preserve financial history; use a forward migration.");
}
