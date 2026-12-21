using Microsoft.EntityFrameworkCore;
using RY.Treasury.Application;

namespace RY.Treasury.Infrastructure;

internal sealed class TreasuryDbContext(DbContextOptions<TreasuryDbContext> options) : DbContext(options), ITreasuryStore
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(TreasuryModule.Schema);
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
