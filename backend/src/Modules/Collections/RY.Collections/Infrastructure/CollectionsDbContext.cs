using Microsoft.EntityFrameworkCore;
using RY.Collections.Application;

namespace RY.Collections.Infrastructure;

internal sealed class CollectionsDbContext(DbContextOptions<CollectionsDbContext> options) : DbContext(options), ICollectionsStore
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(CollectionsModule.Schema);
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
