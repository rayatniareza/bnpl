using Microsoft.EntityFrameworkCore;
using RY.Treasury.Application;
using RY.Treasury.Domain;

namespace RY.Treasury.Infrastructure;

internal sealed class TreasuryDbContext(DbContextOptions<TreasuryDbContext> options) : DbContext(options), ITreasuryStore
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(TreasuryModule.Schema);
        var source = builder.Entity<FundingSource>().ToTable("funding_sources", t => t.HasCheckConstraint("funding_capacity",
            "ceiling > 0 AND received BETWEEN 0 AND ceiling AND repaid BETWEEN 0 AND received AND allocated BETWEEN 0 AND received-repaid AND effective_to>effective_from"));
        source.HasIndex(s => s.Code).IsUnique();
        var requests = builder.Entity<FundingTransfer>().ToTable("funding_transfers", t => t.HasCheckConstraint("funding_approval",
            "amount > 0 AND (approver_id IS NULL OR approver_id <> maker_id) AND (status <> 'Completed' OR journal_id IS NOT NULL)"));
        requests.HasOne<FundingSource>().WithMany().HasForeignKey(x => x.SourceId).OnDelete(DeleteBehavior.Restrict);
        requests.HasIndex(x => new { x.SourceId, x.Key }).IsUnique();
        requests.HasIndex(x => x.SourceId).IsUnique().HasFilter("status IN ('PendingApproval','Approved','Processing')");
        requests.HasIndex(x => x.IntentId).IsUnique();
        requests.HasIndex(x => x.JournalId).IsUnique();
        requests.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        var allocations = builder.Entity<Allocation>().ToTable("allocations", t => t.HasCheckConstraint("positive_allocation", "amount > 0"));
        allocations.HasKey(x => new { x.OrderId, x.SourceId });
        allocations.HasOne<FundingSource>().WithMany().HasForeignKey(x => x.SourceId).OnDelete(DeleteBehavior.Restrict);
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
