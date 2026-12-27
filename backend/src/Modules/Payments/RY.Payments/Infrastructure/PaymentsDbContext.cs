using Microsoft.EntityFrameworkCore;
using RY.Payments.Domain;
using RY.Payments.Application;

namespace RY.Payments.Infrastructure;

internal sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options), IPaymentsStore
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(PaymentsModule.Schema);
        var intents = builder.Entity<Intent>().ToTable("intents", table => table.HasCheckConstraint("positive_intent", "amount_rial > 0"));
        intents.Property(x => x.Purpose).HasConversion<string>();
        intents.Property(x => x.Status).HasConversion<string>();
        intents.HasIndex(x => new { x.Purpose, x.BusinessId }).IsUnique();
        intents.HasIndex(x => new { x.Purpose, x.PartyId, x.Key }).IsUnique();
        intents.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        var attempts = builder.Entity<Attempt>().ToTable("provider_attempts");
        attempts.HasKey(x => new { x.IntentId, x.SequenceNumber });
        attempts.Property(x => x.Mode).HasConversion<string>();
        attempts.HasIndex(x => x.Reference).IsUnique();
        attempts.HasOne<Intent>().WithMany().HasForeignKey(x => x.IntentId).OnDelete(DeleteBehavior.Restrict);
        var resolutions = builder.Entity<PaymentResolution>().ToTable("resolutions");
        resolutions.Property(x => x.Outcome).HasConversion<string>();
        resolutions.HasIndex(x => x.IntentId).IsUnique();
        resolutions.HasIndex(x => new { x.Status, x.RequestedAtUtc });
        resolutions.HasOne<Intent>().WithMany().HasForeignKey(x => x.IntentId).OnDelete(DeleteBehavior.Restrict);
        var proof = builder.Entity<Evidence>().ToTable("evidence", t => t.HasCheckConstraint("positive_evidence", "amount_rial > 0"));
        proof.Property(x => x.Purpose).HasConversion<string>();
        proof.HasIndex(x => x.IntentId).IsUnique();
        proof.HasIndex(x => new { x.Provider, x.ProviderReference }).IsUnique();
        proof.HasOne<Intent>().WithMany().HasForeignKey(x => x.IntentId).OnDelete(DeleteBehavior.Restrict);
        var used = builder.Entity<Consumption>().ToTable("consumption");
        used.HasKey(x => x.EvidenceId);
        used.HasOne<Evidence>().WithMany().HasForeignKey(x => x.EvidenceId).OnDelete(DeleteBehavior.Restrict);
        var deposits = builder.Entity<PspDeposit>().ToTable("psp_deposits");
        deposits.HasKey(x => x.ReceiptId);
        deposits.HasIndex(x => x.IntentId).IsUnique();
        deposits.HasIndex(x => x.JournalId).IsUnique();
        deposits.HasOne<Intent>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        deposits.HasOne<Intent>().WithMany().HasForeignKey(x => x.IntentId).OnDelete(DeleteBehavior.Restrict);
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
