using Microsoft.EntityFrameworkCore;
using RY.Ledger.Application;

namespace RY.Ledger.Infrastructure;

internal sealed class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options), ILedgerStore
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(LedgerModule.Schema);
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
