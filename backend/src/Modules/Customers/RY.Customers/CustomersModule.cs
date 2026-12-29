using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using RY.Customers.Infrastructure.Storage;
using RY.Customers.Presentation;
using RY.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using RY.Customers.Application;
using RY.Customers.Infrastructure;
using RY.Customers.Contracts;

namespace RY.Customers;

public static class CustomersModule
{
    public const string Schema = "customers";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<CustomersDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ICustomerStore>(sp => sp.GetRequiredService<CustomersDbContext>());
        services.AddHttpContextAccessor();
        services.AddScoped<IDocumentStorage, PostgresDocumentStorage>();
        services.AddScoped<ICustomerProvisioner, Provisioner>();
        services.AddScoped<IVerifiedCustomerLookup, VerifiedCustomerLookup>();
        services.AddScoped<ICustomerCreditLookup, VerifiedCustomerLookup>();
        services.AddScoped<ICustomerSupportLookup, SupportLookup>();
        services.AddScoped<CustomerService>();
        services.AddScoped(sp =>
        {
            var http = sp.GetRequiredService<IHttpContextAccessor>().HttpContext;
            Guid.TryParse(http?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id);
            Guid.TryParse(http?.Response.Headers["X-Correlation-ID"].ToString(), out var correlation);
            return new Actor(id, correlation == Guid.Empty ? Guid.NewGuid() : correlation,
                http?.User.FindAll("permission").Select(x => x.Value).ToHashSet() ?? []);
        });
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ICustomerStore>().InitializeAsync(token);

    public static void MapEndpoints(IEndpointRouteBuilder app) => CustomerEndpoints.Map(app);
}
