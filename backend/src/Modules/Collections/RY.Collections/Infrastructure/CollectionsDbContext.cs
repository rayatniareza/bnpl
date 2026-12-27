using Microsoft.EntityFrameworkCore;
using RY.Collections.Application;
using RY.Collections.Domain;

namespace RY.Collections.Infrastructure;

internal sealed class CollectionsDbContext(DbContextOptions<CollectionsDbContext> options) : DbContext(options), ICollectionsStore
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(CollectionsModule.Schema);
        var cases = builder.Entity<CollectionCase>().ToTable("cases");
        cases.HasKey(x => x.InstallmentId);
        cases.HasIndex(x => new { x.ClearedAtUtc, x.InstallmentId });
        var contacts = builder.Entity<Contact>().ToTable("contacts");
        contacts.HasOne<CollectionCase>().WithMany().HasForeignKey(x => x.InstallmentId).OnDelete(DeleteBehavior.Restrict);
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
