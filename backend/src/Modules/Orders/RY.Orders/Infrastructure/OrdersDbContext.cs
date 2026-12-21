using Microsoft.EntityFrameworkCore;
using RY.Orders.Application;
using RY.Orders.Domain;

namespace RY.Orders.Infrastructure;

internal sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options), IOrdersStore
{
    internal DbSet<Purchase> Orders => Set<Purchase>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(OrdersModule.Schema);
        var orders = builder.Entity<Purchase>().ToTable("purchases", table =>
        {
            table.HasCheckConstraint("order_amounts", "gross_rial > 0 AND commission_rial >= 0 AND merchant_net_rial = gross_rial - commission_rial AND merchant_net_rial >= 0");
            table.HasCheckConstraint("order_split", "(principal_rial IS NULL AND immediate_rial IS NULL) OR (principal_rial IS NOT NULL AND immediate_rial IS NOT NULL AND principal_rial > 0 AND immediate_rial >= 0 AND principal_rial = gross_rial - immediate_rial)");
            table.HasCheckConstraint("order_confirmed", "status NOT IN ('Confirmed','PartiallyRefunded','Refunded') OR (journal_id IS NOT NULL AND contract_id IS NOT NULL AND draw_id IS NOT NULL AND confirmed_at_utc IS NOT NULL)");
        });
        orders.Property(x => x.Sequence).UseIdentityAlwaysColumn();
        orders.Property(x => x.Status).HasConversion<string>();
        orders.Property(x => x.Version).IsConcurrencyToken();
        orders.HasIndex(x => x.Sequence).IsUnique();
        orders.HasIndex(x => x.TokenHash).IsUnique();
        orders.HasIndex(x => new { x.MerchantId, x.Key }).IsUnique();
        orders.HasIndex(x => new { x.MerchantId, x.Reference }).IsUnique();
        orders.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
        orders.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc });
        orders.HasIndex(x => x.ReservationId).IsUnique();
        orders.HasIndex(x => x.IntentId).IsUnique();
        orders.HasIndex(x => x.JournalId).IsUnique();
        orders.HasIndex(x => x.DrawId).IsUnique();
        var history = builder.Entity<Transition>().ToTable("order_history");
        history.HasKey(x => new { x.OrderId, x.Version });
        history.HasOne<Purchase>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }
    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
