using Microsoft.EntityFrameworkCore;
using RY.Settlement.Application;

namespace RY.Settlement.Infrastructure;

internal sealed class SettlementDbContext(DbContextOptions<SettlementDbContext> options) : DbContext(options), ISettlementStore
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(SettlementModule.Schema);
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
