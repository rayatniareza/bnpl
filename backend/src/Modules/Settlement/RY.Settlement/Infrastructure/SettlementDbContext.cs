using Microsoft.EntityFrameworkCore;
using RY.Settlement.Application;
using RY.Settlement.Domain;

namespace RY.Settlement.Infrastructure;

internal sealed class SettlementDbContext(DbContextOptions<SettlementDbContext> options) : DbContext(options), ISettlementStore
{
    public DbSet<Payable> Payables => Set<Payable>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(SettlementModule.Schema);
        var rows = builder.Entity<Payable>().ToTable("payables", table => table.HasCheckConstraint("payable_amounts",
            "gross > 0 AND commission >= 0 AND net = gross - commission AND net >= 0 AND paid BETWEEN 0 AND net AND adjusted BETWEEN 0 AND net"));
        rows.HasKey(x => x.OrderId);
        rows.HasIndex(x => x.JournalId).IsUnique();
        rows.HasIndex(x => new { x.MerchantId, x.EligibleOn, x.BatchId });
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
