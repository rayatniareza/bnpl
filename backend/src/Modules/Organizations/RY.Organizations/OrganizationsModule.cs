using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Organizations.Application;
using RY.Organizations.Contracts;
using RY.Organizations.Infrastructure;
using RY.Organizations.Presentation;

namespace RY.Organizations;

public static partial class OrganizationsModule
{
    public const string Schema = "organizations";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<OrganizationsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IOrganizationsStore>(sp => sp.GetRequiredService<OrganizationsDbContext>());
        services.AddScoped<OrganizationService>();
        services.AddScoped<IOrganizationQueries, OrganizationQueries>();
        RegisterExcel(services);
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IOrganizationsStore>().InitializeAsync(token);

    public static void MapEndpoints(IEndpointRouteBuilder app)
    {
        OrganizationEndpoints.Map(app);
        MapExcel(app);
    }

    static partial void RegisterExcel(IServiceCollection services);
    static partial void MapExcel(IEndpointRouteBuilder app);
}
