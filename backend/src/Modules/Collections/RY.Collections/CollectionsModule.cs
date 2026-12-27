using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Collections.Application;
using RY.Collections.Infrastructure;

namespace RY.Collections;

public static class CollectionsModule
{
    public const string Schema = "collections";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.CollectionEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<CollectionsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ICollectionsStore>(sp => sp.GetRequiredService<CollectionsDbContext>());
        services.AddScoped<CollectionDesk>();
        services.AddScoped<ICollectionDesk>(sp => sp.GetRequiredService<CollectionDesk>());
        services.AddHostedService<CollectionWorker>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ICollectionsStore>().InitializeAsync(token);
}
