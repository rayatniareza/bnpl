using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Treasury.Application;
using RY.Treasury.Infrastructure;

namespace RY.Treasury;

public static class TreasuryModule
{
    public const string Schema = "treasury";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<TreasuryDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ITreasuryStore>(sp => sp.GetRequiredService<TreasuryDbContext>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ITreasuryStore>().InitializeAsync(token);
}
