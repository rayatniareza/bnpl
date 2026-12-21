using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Ledger.Infrastructure.Migrations;

[DbContext(typeof(LedgerDbContext))]
[Migration("20261220133000_InitialLedger")]
internal sealed class InitialLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("ledger");
        foreach (var script in new[] { "schema", "chart", "enforcement" })
        {
            using var reader = new StreamReader(typeof(InitialLedger).Assembly.GetManifestResourceStream(
                typeof(InitialLedger), $"sql.{script}.sql") ?? throw new InvalidOperationException(script));
            migrationBuilder.Sql(reader.ReadToEnd());
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve financial history. Apply a forward migration instead.");
}

// Ledger uses SQL commands rather than EF-tracked business entities.
[DbContext(typeof(LedgerDbContext))]
internal sealed class LedgerDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema("ledger");
}
