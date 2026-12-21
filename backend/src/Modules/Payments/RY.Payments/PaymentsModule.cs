using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Payments.Application;
using RY.Payments.Infrastructure;
using RY.Payments.Contracts;
using RY.Credit.Contracts;

namespace RY.Payments;

public static class PaymentsModule
{
    public const string Schema = "payments";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.PaymentEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<PaymentsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IPaymentsStore>(sp => sp.GetRequiredService<PaymentsDbContext>());
        services.AddScoped<IPaymentProvider, LocalProvider>();
        services.AddScoped<PaymentOperations>();
        services.AddScoped<IPaymentOperations>(sp => sp.GetRequiredService<PaymentOperations>());
        services.AddScoped<ICreditPaymentVerification>(sp => sp.GetRequiredService<PaymentOperations>());
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IPaymentsStore>().InitializeAsync(token);
}
