using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Reconciliation.Application;
using RY.Reconciliation.Infrastructure;

namespace RY.Reconciliation;

public static class ReconciliationModule
{
    public const string Schema = "reconciliation";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<ReconciliationDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IReconciliationStore>(sp => sp.GetRequiredService<ReconciliationDbContext>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IReconciliationStore>().InitializeAsync(token);
}
