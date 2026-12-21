using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RY.Products.Application;
using RY.Products.Contracts;
using RY.Products.Domain;
using RY.Products.Infrastructure;

namespace RY.Products;

public static class ProductsModule
{
    public static void MapEndpoints(IEndpointRouteBuilder app) => Presentation.ProductEndpoints.Map(app);
    public const string Schema = "products";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<ProductsDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IProductsStore>(_ => new PostgresProductsStore(postgres));
        services.AddScoped<ProductCatalog>();
        services.AddScoped<IProductCatalogQuery>(sp => sp.GetRequiredService<ProductCatalog>());
        services.AddSingleton<IProductEligibilityService, ProductEligibility>();
        services.AddSingleton<IPurchaseBreakdown, PurchaseBreakdown>();
    }

    public static async Task MigrateAsync(IServiceProvider scope, CancellationToken token)
    {
        await scope.GetRequiredService<ProductsDbContext>().Database.MigrateAsync(token);
        if (scope.GetService<IHostEnvironment>()?.IsDevelopment() == true)
            await ProductReferenceData.SeedAsync(scope.GetRequiredService<IProductsStore>(), token);
    }
}
