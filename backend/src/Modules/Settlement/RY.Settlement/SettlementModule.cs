using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Settlement.Application;
using RY.Settlement.Infrastructure;

namespace RY.Settlement;

public static class SettlementModule
{
    public const string Schema = "settlement";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<SettlementDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ISettlementStore>(sp => sp.GetRequiredService<SettlementDbContext>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ISettlementStore>().InitializeAsync(token);
}
