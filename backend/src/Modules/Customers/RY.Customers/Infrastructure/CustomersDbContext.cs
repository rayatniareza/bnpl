using Microsoft.EntityFrameworkCore;
using RY.Customers.Application;
using RY.Customers.Domain;
using RY.Customers.Infrastructure.Storage;

namespace RY.Customers.Infrastructure;

internal sealed partial class CustomersDbContext(DbContextOptions<CustomersDbContext> options)
    : DbContext(options), ICustomerStore
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(CustomersModule.Schema);
        model.HasSequence<long>("customer_number", CustomersModule.Schema);
        var c = model.Entity<Customer>().ToTable("customers");
        c.Property(x => x.Id).ValueGeneratedNever();
        c.Property(x => x.Version).IsConcurrencyToken();
        c.Property(x => x.Status).HasConversion<string>();
        c.Property(x => x.KycStatus).HasConversion<string>();
        c.Property(x => x.VerifiedNationalId).HasMaxLength(10);
        c.ComplexProperty(x => x.Person);
        c.Ignore(x => x.Current);
        c.HasIndex(x => x.IdentityId).IsUnique();
        c.HasIndex(x => x.CustomerNumber).IsUnique();
        c.HasIndex(x => x.Mobile).IsUnique();
        c.HasIndex(x => x.VerifiedNationalId).IsUnique();
        c.HasIndex(x => new { x.CreatedAt, x.Id });
        c.HasMany(x => x.Applications).WithOne().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);

        var a = model.Entity<KycApplication>().ToTable("kyc_applications");
        a.Property(x => x.Id).ValueGeneratedNever();
        a.Property(x => x.Version).IsConcurrencyToken();
        a.Property(x => x.Status).HasConversion<string>();
        a.ComplexProperty(x => x.Snapshot);
        a.Ignore(x => x.Latest);
        a.HasIndex(x => new { x.CustomerId, x.ApplicationVersion }).IsUnique();
        a.HasIndex(x => x.CustomerId).IsUnique().HasFilter("status IN ('Draft','Submitted','UnderReview')");
        a.HasIndex(x => new { x.Status, x.SubmittedAt });
        a.HasMany(x => x.Documents).WithOne().HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Restrict);

        var d = model.Entity<CustomerDocument>().ToTable("documents");
        d.Property(x => x.Id).ValueGeneratedNever();
        d.Property(x => x.DocumentType).HasConversion<string>();
        d.Property(x => x.ReviewStatus).HasConversion<string>();
        d.HasIndex(x => new { x.ApplicationId, x.DocumentType, x.Version }).IsUnique();
        var log = model.Entity<CustomerActivity>().ToTable("customer_activity");
        log.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        log.HasIndex(x => new { x.CustomerId, x.OccurredAt });
        ConfigureFollowUps(model);
        foreach (var type in model.Model.GetEntityTypes())
        {
            foreach (var p in type.GetProperties())
                p.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name));
            foreach (var complex in type.GetComplexProperties())
                foreach (var p in complex.ComplexType.GetProperties())
                    p.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name));
        }
        PostgresDocumentStorage.Configure(model);
    }

    public Task InitializeAsync(CancellationToken cancellationToken) => Database.MigrateAsync(cancellationToken);

    public async Task<CustomerLink?> LinkAsync(Guid identityId, CancellationToken ct)
    {
        // Login already holds Identity's mobile lock. Suspension takes the customer lock first.
        // Existing immutable links need no write lock or KYC graph loading on login.
        var link = Set<Customer>().Where(x => x.IdentityId == identityId).Select(x => new CustomerLink(x.Id, x.Mobile));
        if (await link.SingleOrDefaultAsync(ct) is { } existing) return existing;
        await LockAsync(identityId, ct);
        return await link.SingleOrDefaultAsync(ct);
    }

    public async Task<Customer?> FindAsync(CustomerKey key, bool writing, CancellationToken ct)
    {
        var query = Set<Customer>().AsQueryable();
        if (key.IdentityId is Guid identity)
        {
            if (writing) await LockAsync(identity, ct);
            query = query.Where(x => x.IdentityId == identity);
        }
        else if (key.CustomerId is Guid customer) query = query.Where(x => x.Id == customer);
        else if (key.ApplicationId is Guid app) query = query.Where(x => x.Applications.Any(a => a.Id == app));
        else if (key.DocumentId is Guid doc)
            query = query.Where(x => x.Applications.Any(a => a.Documents.Any(d => d.Id == doc)));
        else throw new ArgumentException(nameof(key));
        if (writing && key.IdentityId == null)
        {
            var owner = await query.Select(x => (Guid?)x.IdentityId).SingleOrDefaultAsync(ct);
            if (owner == null) return null;
            await LockAsync(owner.Value, ct);
        }
        if (!writing) query = query.AsNoTracking();
        return await query.Include(x => x.Applications).ThenInclude(a => a.Documents).AsSingleQuery().SingleOrDefaultAsync(ct);
    }

    private Task LockAsync(Guid identity, CancellationToken ct) => Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(21201, hashtext({identity.ToString()}))", ct);

    public async Task<Customer> CreateAsync(Guid identityId, string mobile, DateTimeOffset now, CancellationToken ct)
    {
        long n = await Database.SqlQuery<long>($"SELECT nextval('customers.customer_number') AS \"Value\"").SingleAsync(ct);
        var customer = new Customer(identityId, mobile, $"RY-C-{n:D8}", now);
        Add(customer);
        return customer;
    }

    public async Task<bool> TakenAsync(Guid customerId, string nationalId, CancellationToken ct)
    {
        await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(21202, hashtext({nationalId}))", ct);
        return await Set<Customer>().AnyAsync(x => x.Id != customerId && x.VerifiedNationalId == nationalId, ct);
    }

    public async Task SaveAsync(CustomerActivity activity, CancellationToken ct)
    {
        Add(activity);
        await SaveChangesAsync(ct);
    }
}
