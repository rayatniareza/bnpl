using Microsoft.EntityFrameworkCore;

namespace RY.Risk.Infrastructure;

internal sealed class RiskDbContext(DbContextOptions<RiskDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder) => builder.HasDefaultSchema(RiskModule.Schema);
}
