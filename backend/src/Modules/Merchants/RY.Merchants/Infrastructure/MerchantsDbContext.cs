using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RY.Merchants.Application;
using RY.Merchants.Domain;

namespace RY.Merchants.Infrastructure;

internal sealed class MerchantsDbContext(DbContextOptions<MerchantsDbContext> options) : DbContext(options), IMerchantsStore
{
    private sealed record DocumentObject(Guid Id, byte[] Content, string Sha256);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(MerchantsModule.Schema);
        foreach (var sequence in new[] { "merchant_number", "terminal_number", "contract_number" })
            builder.HasSequence<long>(sequence);

        var m = builder.Entity<Merchant>().ToTable("merchants");
        m.Property(x => x.Id).ValueGeneratedNever();
        m.Property(x => x.Version).IsConcurrencyToken();
        m.Property(x => x.MerchantNumber).HasMaxLength(32);
        m.HasIndex(x => x.MerchantNumber).IsUnique();
        m.HasIndex(x => new { x.Status, x.CreatedAt, x.Id });
        m.Property(x => x.Status).HasConversion<string>();
        m.Property(x => x.VerificationStatus).HasConversion<string>();
        m.Ignore(x => x.RequiresMainBranch);
        var profile = m.ComplexProperty(x => x.Profile);
        profile.Property(x => x.MerchantType).HasConversion<string>();
        profile.Property(x => x.BusinessChannel).HasConversion<string>();

        var b = Resource<Branch>(builder, "branches");
        b.ComplexProperty(x => x.Information).Property(x => x.BranchType).HasConversion<string>();
        b.Property(x => x.Status).HasConversion<string>();
        b.HasAlternateKey(x => new { x.MerchantId, x.Id });
        b.HasIndex(x => x.MerchantId).IsUnique().HasFilter("is_main_branch");

        var t = Resource<Terminal>(builder, "terminals");
        t.Property(x => x.Status).HasConversion<string>();
        t.Property(x => x.TerminalType).HasConversion<string>();
        t.HasIndex(x => x.TerminalNumber).IsUnique();
        t.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.MerchantId, x.BranchId })
            .HasPrincipalKey(x => new { x.MerchantId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var a = Resource<Agreement>(builder, "contracts");
        a.ComplexProperty(x => x.Dates);
        a.ComplexProperty(x => x.CommissionPolicy);
        var policy = a.ComplexProperty(x => x.SettlementPolicy);
        policy.Property(x => x.SettlementFrequency).HasConversion<string>();
        policy.Property(x => x.SettlementCalendarPolicy).HasConversion<string>();
        a.Property(x => x.Status).HasConversion<string>();
        a.HasIndex(x => new { x.MerchantId, x.ContractNumber, x.ContractVersion }).IsUnique();
        a.Ignore(x => x.OperationalWindow);

        var bank = Resource<BankAccount>(builder, "bank_accounts");
        bank.Property(x => x.Iban).HasMaxLength(26);
        bank.Property(x => x.VerificationStatus).HasConversion<string>();
        bank.HasIndex(x => new { x.MerchantId, x.Iban }).IsUnique();

        var d = Resource<MerchantDocument>(builder, "documents");
        d.Property(x => x.DocumentType).HasConversion<string>();
        d.Property(x => x.ReviewStatus).HasConversion<string>();
        d.HasIndex(x => new { x.MerchantId, x.DocumentType, x.DocumentVersion }).IsUnique();
        var bytes = builder.Entity<DocumentObject>().ToTable("document_objects");
        bytes.HasKey(x => x.Id);
        bytes.Property(x => x.Id).ValueGeneratedNever();
        bytes.Property(x => x.Sha256).HasMaxLength(64);
        bytes.HasOne<MerchantDocument>().WithOne().HasForeignKey<DocumentObject>(x => x.Id).OnDelete(DeleteBehavior.Restrict);

        var u = Resource<Membership>(builder, "memberships");
        u.Property(x => x.Role).HasConversion<string>();
        u.Property(x => x.Status).HasConversion<string>();
        u.HasIndex(x => new { x.MerchantId, x.IdentityId }).IsUnique();
        u.HasIndex(x => new { x.IdentityId, x.Status });
        u.Ignore(x => x.IsActiveOwner);
        u.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.MerchantId, x.BranchId })
            .HasPrincipalKey(x => new { x.MerchantId, x.Id }).OnDelete(DeleteBehavior.Restrict);

        var c = builder.Entity<Category>().ToTable("categories");
        c.Property(x => x.Id).ValueGeneratedNever();
        c.Property(x => x.Version).IsConcurrencyToken();
        c.Property(x => x.Code).HasMaxLength(32);
        c.HasIndex(x => x.Code).IsUnique();
        c.HasOne<Category>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        c.HasData(ReferenceCategories());

        foreach (var entity in builder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
                property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
            foreach (var complex in entity.GetComplexProperties())
                foreach (var property in complex.ComplexType.GetProperties())
                    property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
        }
    }

    private static EntityTypeBuilder<T> Resource<T>(ModelBuilder builder, string table) where T : MerchantResource
    {
        var entity = builder.Entity<T>().ToTable(table);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.Version).IsConcurrencyToken();
        entity.HasOne<Merchant>().WithMany().HasForeignKey(x => x.MerchantId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(x => new { x.MerchantId, x.CreatedAt, x.Id });
        return entity;
    }

    private static Category[] ReferenceCategories()
    {
        (string Code, string Name)[] values = [("CLOTHING", "پوشاک"), ("DIGITAL", "کالای دیجیتال"), ("HOME", "لوازم خانگی"),
            ("GROCERY", "سوپرمارکت"), ("BEAUTY", "آرایشی و بهداشتی"), ("HEALTH", "سلامت و درمان"),
            ("FOOD", "رستوران و کافه"), ("TRAVEL", "سفر و گردشگری"), ("EDUCATION", "آموزش"), ("SERVICES", "خدمات"), ("OTHER", "سایر")];
        return values.Select((x, i) => new Category(new Guid(0x03000300, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)(i + 1)), x.Code, x.Name, null, null, true, (i + 1) * 10)).ToArray();
    }

    public Task InitializeAsync(CancellationToken ct) => Database.MigrateAsync(ct);

    public Task LockAsync(string key, CancellationToken ct)
    {
        if (System.Transactions.Transaction.Current is null)
            throw new InvalidOperationException("Merchant writes require the host transaction.");
        return Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(21303, hashtext({key}))", ct);
    }

    public async Task<string> NextNumberAsync(string type, CancellationToken ct)
    {
        var (query, prefix) = type switch
        {
            "merchant" => ("SELECT nextval('merchants.merchant_number') AS \"Value\"", "RY-M-"),
            "terminal" => ("SELECT nextval('merchants.terminal_number') AS \"Value\"", "RY-T-"),
            "contract" => ("SELECT nextval('merchants.contract_number') AS \"Value\"", "RY-MC-"),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        return prefix + (await Database.SqlQueryRaw<long>(query).SingleAsync(ct)).ToString("D8", CultureInfo.InvariantCulture);
    }

    public Task<Merchant?> FindAsync(Guid merchantId, CancellationToken ct) => Set<Merchant>().SingleOrDefaultAsync(x => x.Id == merchantId, ct);

    public Task<bool> IdentifierTakenAsync(string identifier, Guid? except, CancellationToken ct) =>
        Set<Merchant>().AnyAsync(x => x.Id != except && x.Profile.NationalIdentifier == identifier, ct);

    public async Task<MerchantPage<Merchant>> SearchAsync(MerchantFilter filter, CancellationToken ct)
    {
        var query = Set<Merchant>().AsNoTracking();
        if (filter.Status is { } status) query = query.Where(x => x.Status == status);
        if (filter.Search is { } search)
            query = query.Where(x => x.MerchantNumber.Contains(search.ToUpperInvariant()) || x.Profile.DisplayName.Contains(search) || x.Profile.LegalName.Contains(search));
        var total = await query.CountAsync(ct);
        var sorted = (filter.Sort, filter.Ascending) switch
        {
            ("merchantNumber", true) => query.OrderBy(x => x.MerchantNumber),
            ("merchantNumber", false) => query.OrderByDescending(x => x.MerchantNumber),
            ("displayName", true) => query.OrderBy(x => x.Profile.DisplayName),
            ("displayName", false) => query.OrderByDescending(x => x.Profile.DisplayName),
            ("status", true) => query.OrderBy(x => x.Status),
            ("status", false) => query.OrderByDescending(x => x.Status),
            (_, true) => query.OrderBy(x => x.CreatedAt),
            _ => query.OrderByDescending(x => x.CreatedAt)
        };
        return new(await sorted.ThenBy(x => x.Id).Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToArrayAsync(ct), total, filter.Page, filter.PageSize);
    }

    public async Task<MerchantMetrics> MetricsAsync(CancellationToken ct) => new(
        await Set<Merchant>().CountAsync(ct), await Set<Merchant>().CountAsync(x => x.Status == MerchantStatus.Active, ct),
        await Set<Branch>().CountAsync(ct), await Set<Terminal>().CountAsync(ct));

    public Task<T[]> ResourcesAsync<T>(Guid merchantId, CancellationToken ct) where T : MerchantResource =>
        Set<T>().Where(x => x.MerchantId == merchantId).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToArrayAsync(ct);
    public Task<T?> ResourceAsync<T>(Guid merchantId, Guid id, CancellationToken ct) where T : MerchantResource =>
        Set<T>().SingleOrDefaultAsync(x => x.MerchantId == merchantId && x.Id == id, ct);
    public Task<Membership[]> MembershipsAsync(Guid identityId, CancellationToken ct) =>
        Set<Membership>().AsNoTracking().Where(x => x.IdentityId == identityId).ToArrayAsync(ct);
    public Task<Category[]> CategoriesAsync(CancellationToken ct) => Set<Category>().OrderBy(x => x.SortOrder).ThenBy(x => x.Code).ToArrayAsync(ct);
    public Task<byte[]?> DocumentBytesAsync(Guid docId, CancellationToken ct) =>
        Set<DocumentObject>().Where(x => x.Id == docId).Select(x => x.Content).SingleOrDefaultAsync(ct);
    void IMerchantsStore.Add<T>(T value) => Add(value);
    public void AddDocumentBytes(Guid docId, byte[] bytes) => Add(new DocumentObject(docId, bytes, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))));
    public Task SaveAsync(CancellationToken ct) => SaveChangesAsync(ct);
}
