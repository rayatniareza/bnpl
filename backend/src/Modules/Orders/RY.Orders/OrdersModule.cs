using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Orders.Application;
using RY.Orders.Infrastructure;

namespace RY.Orders;

public static class OrdersModule
{
    public const string Schema = "orders";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.OrderEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<OrdersDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IOrdersStore>(sp => sp.GetRequiredService<OrdersDbContext>());
        services.AddScoped<SalesDesk>();
        services.AddScoped<ICheckout, Checkout>();
        services.AddScoped<CheckoutProcessor>();
        services.AddHostedService<CheckoutWorker>();
        services.AddScoped<ISalesDesk>(sp => sp.GetRequiredService<SalesDesk>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IOrdersStore>().InitializeAsync(token);
}
