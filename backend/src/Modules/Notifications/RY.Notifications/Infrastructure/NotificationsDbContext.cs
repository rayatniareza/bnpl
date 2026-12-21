using Microsoft.EntityFrameworkCore;
using RY.Notifications.Application;

namespace RY.Notifications.Infrastructure;

internal sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options), INotificationsStore
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(NotificationsModule.Schema);
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
