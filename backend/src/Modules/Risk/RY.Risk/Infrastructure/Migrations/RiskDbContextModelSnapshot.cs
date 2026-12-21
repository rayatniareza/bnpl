using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Risk.Infrastructure.Migrations;

[DbContext(typeof(RiskDbContext))]
internal sealed class RiskDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => BuildRiskModel(modelBuilder);

    internal static void BuildRiskModel(ModelBuilder modelBuilder)
    {
        // The module owns its SQL schema through migrations; there are no EF-mapped entities.
        modelBuilder.HasDefaultSchema(RiskModule.Schema)
            .HasAnnotation("ProductVersion", "10.0.16")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);
        modelBuilder.UseIdentityByDefaultColumns();
    }
}
