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
        var batches = builder.Entity<PayoutBatch>().ToTable("payout_batches", t => t.HasCheckConstraint("payout_valid",
            "amount_rial > 0 AND (approver_id IS NULL OR approver_id <> maker_id) AND (status <> 'Completed' OR journal_id IS NOT NULL)"));
        batches.HasIndex(x => new { x.MerchantId, x.Key }).IsUnique();
        batches.HasIndex(x => x.IntentId).IsUnique();
        batches.HasIndex(x => x.JournalId).IsUnique();
        batches.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        batches.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        var items = builder.Entity<PayoutItem>().ToTable("payout_items", t => t.HasCheckConstraint("payout_item_positive", "amount_rial > 0"));
        items.HasKey(x => new { x.BatchId, x.OrderId });
        items.HasOne<Payable>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
