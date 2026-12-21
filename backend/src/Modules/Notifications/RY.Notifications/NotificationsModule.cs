using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Notifications.Application;
using RY.Notifications.Infrastructure;

namespace RY.Notifications;

public static class NotificationsModule
{
    public const string Schema = "notifications";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<NotificationsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<INotificationsStore>(sp => sp.GetRequiredService<NotificationsDbContext>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<INotificationsStore>().InitializeAsync(token);
}
