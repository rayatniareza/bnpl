using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Orders.Application;
using RY.Orders.Infrastructure;
using Microsoft.AspNetCore.Authentication;

namespace RY.Orders;

public static class OrdersModule
{
    public const string Schema = "orders";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app)
    {
        Presentation.OrderEndpoints.Map(app);
        Presentation.IntegrationEndpoints.Map(app);
    }

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<OrdersDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IOrdersStore>(sp => sp.GetRequiredService<OrdersDbContext>());
        services.AddScoped<SalesDesk>();
        services.AddScoped<IIntegrationDesk, IntegrationDesk>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, Presentation.ClientAuthentication>("MerchantClient", _ => { });
        services.AddAuthorization(options => options.AddPolicy("MerchantClient", policy =>
            policy.AddAuthenticationSchemes("MerchantClient").RequireAuthenticatedUser().RequireClaim("client")));
        services.AddScoped<ICheckout, Checkout>();
        services.AddScoped<ICustomerPurchases, CustomerPurchases>();
        services.AddScoped<IOperatorOrders, OperatorOrders>();
        services.AddScoped<CheckoutProcessor>();
        services.AddScoped<LocalWebhook>();
        services.AddScoped<Refunds>();
        services.AddScoped<IRefunds>(sp => sp.GetRequiredService<Refunds>());
        services.AddScoped<PurchaseConfirmation>();
        services.AddHostedService<CheckoutWorker>();
        services.AddScoped<ISalesDesk>(sp => sp.GetRequiredService<SalesDesk>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IOrdersStore>().InitializeAsync(token);
}
