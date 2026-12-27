using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Notifications.Application;
using RY.Notifications.Infrastructure;

namespace RY.Notifications;

public static class NotificationsModule
{
    public const string Schema = "notifications";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.InboxEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<NotificationsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<INotificationsStore>(sp => sp.GetRequiredService<NotificationsDbContext>());
        services.AddScoped<Inbox>();
        services.AddScoped<IInbox>(sp => sp.GetRequiredService<Inbox>());
        services.AddScoped<Contracts.INotificationPublisher>(sp => sp.GetRequiredService<Inbox>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<INotificationsStore>().InitializeAsync(token);
}
