using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Audit.Application;
using RY.Audit.Contracts;
using RY.Audit.Infrastructure;
using RY.Audit.Presentation;

namespace RY.Audit;

public static class AuditModule
{
    public const string Schema = "audit";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<AuditDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IAuditStore>(sp => sp.GetRequiredService<AuditDbContext>());
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddSingleton<AuditQueryValidator>();
    }

    public static void MapEndpoints(IEndpointRouteBuilder app) => AuditEndpoints.Map(app);

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IAuditStore>().InitializeAsync(token);
}
