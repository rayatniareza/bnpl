using Microsoft.EntityFrameworkCore;
using RY.Reconciliation.Application;
using RY.Reconciliation.Domain;

namespace RY.Reconciliation.Infrastructure;

internal sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options), IReconciliationStore
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(ReconciliationModule.Schema);
        var statements = builder.Entity<Statement>().ToTable("statements");
        statements.HasIndex(x => new { x.Kind, x.Digest }).IsUnique();
        statements.HasIndex(x => x.CreatedAtUtc);
        foreach (var column in statements.Metadata.GetProperties())
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
        var cases = builder.Entity<StatementCase>().ToTable("statement_cases");
        cases.HasIndex(x => new { x.StatementId, x.RowNumber }).IsUnique();
        cases.HasIndex(x => new { x.Status, x.InvestigatedAtUtc });
        cases.HasOne<Statement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
        foreach (var column in cases.Metadata.GetProperties())
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
        var actions = builder.Entity<StatementCaseAction>().ToTable("statement_case_actions");
        actions.HasIndex(x => new { x.CaseId, x.AtUtc });
        actions.HasOne<StatementCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        foreach (var column in actions.Metadata.GetProperties())
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
