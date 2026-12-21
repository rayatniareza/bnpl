using Microsoft.EntityFrameworkCore;
using RY.Reconciliation.Application;

namespace RY.Reconciliation.Infrastructure;

internal sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options), IReconciliationStore
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(ReconciliationModule.Schema);
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
