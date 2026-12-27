using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Treasury.Application;
using RY.Treasury.Infrastructure;

namespace RY.Treasury;

public static class TreasuryModule
{
    public const string Schema = "treasury";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.TreasuryEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<TreasuryDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ITreasuryStore>(sp => sp.GetRequiredService<TreasuryDbContext>());
        services.AddScoped<IOrderAllocationsQuery, OrderAllocationsQuery>();
        services.AddScoped<TreasuryOperations>();
        services.AddScoped<ITreasuryOperations>(sp => sp.GetRequiredService<TreasuryOperations>());
        services.AddScoped<Contracts.IPurchaseFunding>(sp => sp.GetRequiredService<TreasuryOperations>());
        services.AddScoped<Contracts.IFundingControlQuery>(sp => sp.GetRequiredService<TreasuryOperations>());
        services.AddHostedService<FundingWorker>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ITreasuryStore>().InitializeAsync(token);
}
