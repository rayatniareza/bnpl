using Microsoft.EntityFrameworkCore;
using RY.Notifications.Application;
using RY.Notifications.Domain;

namespace RY.Notifications.Infrastructure;

internal sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options), INotificationsStore
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(NotificationsModule.Schema);
        var notices = builder.Entity<Notice>().ToTable("inbox");
        notices.Property(n => n.Audience).HasConversion<string>();
        notices.Property(n => n.Kind).HasConversion<string>();
        notices.HasIndex(n => new { n.Audience, n.Recipient, n.Kind, n.Reference }).IsUnique();
        notices.HasIndex(n => new { n.Audience, n.Recipient, n.CreatedAtUtc });
        foreach (var column in notices.Metadata.GetProperties())
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
