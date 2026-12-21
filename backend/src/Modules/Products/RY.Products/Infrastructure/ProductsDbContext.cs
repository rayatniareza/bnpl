using Microsoft.EntityFrameworkCore;

namespace RY.Products.Infrastructure;

internal sealed class ProductsDbContext(DbContextOptions<ProductsDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(ProductsModule.Schema);
}
