using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Reconciliation.Application;
using RY.Reconciliation.Infrastructure;

namespace RY.Reconciliation;

public static class ReconciliationModule
{
    public const string Schema = "reconciliation";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.StatementEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<ReconciliationDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IReconciliationStore>(sp => sp.GetRequiredService<ReconciliationDbContext>());
        services.AddScoped<IStatements, Statements>();
        services.AddSingleton<IStatementWorkbook, StatementWorkbook>();
        services.AddScoped<IControlReport, ControlReport>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IReconciliationStore>().InitializeAsync(token);
}
