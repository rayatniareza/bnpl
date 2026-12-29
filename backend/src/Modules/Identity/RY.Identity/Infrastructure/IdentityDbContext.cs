using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using System.Text.Json;
using RY.Identity.Domain;
using RY.Identity.Application;

namespace RY.Identity.Infrastructure;

internal sealed class LoginFailure
{
    public Guid Id { get; set; }
    public required string Source { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

internal sealed class Account : IdentityUser<Guid>
{
    public bool Admin { get; init; }
    public bool Merchant { get; init; }
    public string? DisplayName { get; set; }
    public bool Suspended { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }

    internal string Scheme => Admin ? "Admin" : Merchant ? "Merchant" : "Customer";
}

internal sealed class Role : IdentityRole<Guid>
{
    public bool System { get; init; }
    public string[] Permissions { get; set; } = [];
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    internal string[] Grants => System && Name == Domain.Permissions.Root ? Domain.Permissions.All : Permissions;
}

internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options)
    : IdentityDbContext<Account, Role, Guid>(options), IIdentityStore
{
    internal DbSet<Challenge> Challenges => Set<Challenge>();
    internal DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.HasDefaultSchema(IdentityModule.Schema);
        model.Entity<Account>().ToTable("users", t => t.HasCheckConstraint("ck_users_single_context", "NOT (admin AND merchant)"))
            .HasIndex(x => x.PhoneNumber).IsUnique();
        model.Entity<Role>().ToTable("roles");
        model.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        model.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        model.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        model.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        model.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        if (model.Model.FindEntityType(typeof(IdentityUserPasskey<Guid>)) is not null)
            model.Entity<IdentityUserPasskey<Guid>>().ToTable("user_passkeys");
        model.Entity<LoginFailure>().ToTable("login_failures").HasIndex(x => new { x.Source, x.CreatedAt });
        model.Entity<Challenge>().ToTable("otp_challenges", t => t.HasCheckConstraint("ck_attempts", "attempts >= 0"));
        model.Entity<Challenge>().HasIndex(x => x.CreatedAt);
        model.Entity<Challenge>().HasIndex(x => new { x.Mobile, x.CreatedAt });
        model.Entity<Challenge>().HasIndex(x => new { x.Source, x.CreatedAt });
        model.Entity<Challenge>().HasIndex(x => x.Mobile).IsUnique().HasFilter("closed_at IS NULL");
        model.Entity<Session>().ToTable("sessions").HasOne<Account>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<Session>().HasIndex(x => new { x.UserId, x.RevokedAt, x.ExpiresAt });
        foreach (var entity in model.Model.GetEntityTypes().Where(e => !e.IsOwned()))
        {
            var table = entity.GetTableName();
            foreach (var p in entity.GetProperties()) p.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name));
            entity.FindPrimaryKey()?.SetName($"pk_{table}");
            foreach (var index in entity.GetIndexes())
                index.SetDatabaseName($"ix_{table}_{string.Join('_', index.Properties.Select(p => p.GetColumnName()))}");
            foreach (var fk in entity.GetForeignKeys())
                fk.SetConstraintName($"fk_{table}_{fk.PrincipalEntityType.GetTableName()}_{fk.Properties.First().GetColumnName()}");
        }
    }

    // The host (or provisioning CLI) holds the ambient transaction through all module writes.
    internal Task LockAsync(string key, CancellationToken ct) => Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 92002))", ct);

    internal async Task<bool> LockMerchantAsync(Guid id, CancellationToken ct)
    {
        var name = await Users.Where(u => u.Id == id && u.Merchant && !u.Admin)
            .Select(u => u.NormalizedUserName).SingleOrDefaultAsync(ct);
        if (name == null) return false;
        await LockAsync("merchant:" + name, ct);
        return true;
    }

    public Task InitializeAsync(CancellationToken cancellationToken) => Database.MigrateAsync(cancellationToken);
}
