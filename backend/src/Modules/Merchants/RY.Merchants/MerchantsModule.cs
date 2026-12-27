using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RY.Merchants.Application;
using RY.Merchants.Contracts;
using RY.Merchants.Infrastructure;
using RY.Merchants.Presentation;

namespace RY.Merchants;

public static class MerchantsModule
{
    public const string Schema = "merchants";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<MerchantsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IMerchantsStore>(sp => sp.GetRequiredService<MerchantsDbContext>());
        services.AddScoped<IMerchantQueries, MerchantQueries>();
        services.AddScoped<IMerchantSales, MerchantQueries>();
        services.AddScoped<IMerchantPayoutDestination, MerchantQueries>();
        services.AddScoped<MerchantService>();
        services.AddHttpContextAccessor();
        services.AddSingleton(sp => new DocumentLimits(Math.Clamp(sp.GetRequiredService<IConfiguration>()
            .GetValue("Documents:MaxBytes", 5 * 1024 * 1024), 1, 5 * 1024 * 1024)));
        services.AddScoped(sp =>
        {
            var http = sp.GetRequiredService<IHttpContextAccessor>().HttpContext;
            var admin = http?.Request.Path.StartsWithSegments("/api/v1/admin") == true;
            Guid.TryParse(http?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id);
            return new RequestActor(id, admin, http?.User.HasClaim("permission", "merchants.read_sensitive") == true,
                sp.GetRequiredService<IWebHostEnvironment>().IsDevelopment());
        });
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IMerchantsStore>().InitializeAsync(token);

    public static void MapEndpoints(IEndpointRouteBuilder app) => MerchantEndpoints.Map(app);
}
