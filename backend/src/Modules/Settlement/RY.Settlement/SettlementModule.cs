using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Settlement.Application;
using RY.Settlement.Infrastructure;

namespace RY.Settlement;

public static class SettlementModule
{
    public const string Schema = "settlement";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.PayableEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<SettlementDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ISettlementStore>(sp => sp.GetRequiredService<SettlementDbContext>());
        services.AddScoped<Contracts.IMerchantPayables, PayableBook>();
        services.AddScoped<IOrderPayableQuery, OrderPayableQuery>();
        services.AddScoped<IMerchantStatements, MerchantStatements>();
        services.AddScoped<Payouts>();
        services.AddScoped<IPayouts>(sp => sp.GetRequiredService<Payouts>());
        services.AddHostedService<PayoutWorker>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ISettlementStore>().InitializeAsync(token);
}
