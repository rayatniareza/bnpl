using Microsoft.EntityFrameworkCore;
using RY.Lending.Application;
using RY.Lending.Domain;

namespace RY.Lending.Infrastructure;

internal sealed class LendingDbContext(DbContextOptions<LendingDbContext> options) : DbContext(options), ILendingStore
{
    public DbSet<Loan> Loans => Set<Loan>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(LendingModule.Schema);
        var loans = builder.Entity<Loan>().ToTable("loans", t => t.HasCheckConstraint("loan_principal",
            "financed > 0 AND initial >= 0 AND gross = financed + initial AND repaid >= 0 AND refunded >= 0 AND repaid + refunded <= financed"));
        loans.Property(x => x.Sequence).UseIdentityAlwaysColumn();
        loans.HasIndex(x => x.OrderId).IsUnique();
        loans.HasIndex(x => x.DrawId).IsUnique();
        loans.HasIndex(x => x.Sequence).IsUnique();
        loans.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc });
        loans.HasMany(x => x.Parts).WithOne().HasForeignKey(x => x.LoanId).OnDelete(DeleteBehavior.Restrict);
        var parts = builder.Entity<Installment>().ToTable("installments", t => t.HasCheckConstraint("valid_schedule",
            "original > 0 AND paid >= 0 AND reduction >= 0 AND paid + reduction <= original AND number > 0 AND (NOT checkout OR (number=1 AND paid=original))"));
        parts.HasIndex(x => new { x.LoanId, x.Number }).IsUnique();
        parts.HasIndex(x => x.Due);
        var allocations = builder.Entity<Allocation>().ToTable("allocations", t => t.HasCheckConstraint("positive_allocation", "amount > 0"));
        allocations.HasKey(x => new { x.OperationId, x.InstallmentId });
        allocations.HasOne<Installment>().WithMany().HasForeignKey(x => x.InstallmentId).OnDelete(DeleteBehavior.Restrict);
        var repayments = builder.Entity<Repayment>().ToTable("repayments", t => t.HasCheckConstraint("positive_repayment", "amount > 0"));
        repayments.HasOne<Loan>().WithMany().HasForeignKey(x => x.LoanId).OnDelete(DeleteBehavior.Restrict);
        repayments.HasIndex(x => new { x.LoanId, x.Key }).IsUnique();
        repayments.HasIndex(x => x.LoanId).IsUnique().HasFilter("status = 'Pending'");
        repayments.HasIndex(x => x.IntentId).IsUnique();
        repayments.HasIndex(x => x.JournalId).IsUnique();
        repayments.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        var corrections = builder.Entity<PrincipalCorrection>().ToTable("principal_corrections", t =>
            t.HasCheckConstraint("valid_principal_correction", "gross_refund > 0 AND principal BETWEEN 0 AND gross_refund"));
        corrections.HasOne<Loan>().WithMany().HasForeignKey(x => x.LoanId).OnDelete(DeleteBehavior.Restrict);
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
