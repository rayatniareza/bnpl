using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RY.Organizations.Application;
using RY.Organizations.Domain;

namespace RY.Organizations.Infrastructure;

internal static class ExcelImports
{
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>().GetSection("Organizations:Excel");
            const int mib = 1024 * 1024;
            var bytes = config.GetValue("MaxBytes", 5 * mib);
            var rows = config.GetValue("MaxRows", 5000);
            var expanded = config.GetValue("MaxExpandedBytes", 20 * mib);
            var minutes = config.GetValue("PreviewMinutes", 30);
            if (bytes is < 1024 or > 20 * mib || rows is < 1 or > 10000 || expanded < bytes ||
                expanded > 64 * mib || minutes is < 1 or > 120)
                throw new InvalidOperationException("Invalid Organizations:Excel limits.");
            return new ExcelImportLimits(bytes, rows, expanded, minutes);
        });
        services.AddScoped<IEmployeeWorkbook, EmployeeWorkbook>();
        services.AddScoped<IExcelImportStore, ExcelImportStore>();
        services.AddScoped<IExcelEmployeeBatch, ExcelEmployeeBatch>();
        services.AddScoped<IExcelPreviewProtection, ExcelPreviewProtection>();
        services.AddScoped<ExcelImportService>();
    }
}

internal sealed partial class OrganizationsDbContext
{
    partial void ConfigureExcel(ModelBuilder builder) => ExcelImportStore.Configure(builder);
}

internal sealed class ExcelImportStore(OrganizationsDbContext db) : IExcelImportStore
{
    private DbSet<ExcelImportBatch> Batches => db.Set<ExcelImportBatch>();

    public static void Configure(ModelBuilder builder)
    {
        var batch = builder.Entity<ExcelImportBatch>();
        batch.ToTable("employee_imports");
        batch.HasKey(b => b.Id);
        batch.Property(b => b.Id).HasColumnName("id");
        batch.Property(b => b.OrganizationId).HasColumnName("organization_id");
        batch.Property(b => b.ActorId).HasColumnName("actor_id");
        batch.Property(b => b.CreatedAt).HasColumnName("created_at");
        batch.Property(b => b.ExpiresAt).HasColumnName("expires_at");
        batch.Property(b => b.ConfirmedAt).HasColumnName("confirmed_at");
        batch.Property(b => b.TotalRows).HasColumnName("total_rows");
        batch.Property(b => b.InvalidRows).HasColumnName("invalid_rows");
        batch.Property(b => b.Payload).HasColumnName("payload");
        batch.Property(b => b.ReportJson).HasColumnName("report_json").HasColumnType("jsonb");
        batch.HasOne<Organization>().WithMany().HasForeignKey(b => b.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        batch.HasIndex(b => new { b.OrganizationId, b.ActorId, b.CreatedAt });
        batch.HasIndex(b => new { b.OrganizationId, b.ActorId, b.ExpiresAt }).HasFilter("payload IS NOT NULL");
    }

    private IQueryable<ExcelImportBatch> Scoped(Guid organizationId, Guid actorId) =>
        Batches.Where(batch => batch.OrganizationId == organizationId && batch.ActorId == actorId);

    public void Add(ExcelImportBatch batch) => Batches.Add(batch);

    public Task<ExcelImportBatch?> FindAsync(Guid organizationId, Guid actorId, Guid id, CancellationToken ct) =>
        Scoped(organizationId, actorId).SingleOrDefaultAsync(b => b.Id == id, ct);

    public async Task<OrganizationPage<ExcelImportSummary>> ListAsync(Guid organizationId, Guid actorId, int page,
        int pageSize, CancellationToken ct)
    {
        var query = Scoped(organizationId, actorId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id).Skip((page - 1) * pageSize)
            .Take(pageSize).Select(b => new ExcelImportSummary(b.Id, b.OrganizationId, b.ConfirmedAt.HasValue ? "Confirmed" : "Preview",
                b.CreatedAt, b.ExpiresAt, b.ConfirmedAt, b.TotalRows, b.TotalRows - b.InvalidRows, b.InvalidRows,
                b.ConfirmedAt.HasValue ? b.TotalRows : 0)).ToArrayAsync(ct);
        return new(items, total, page, pageSize);
    }

    public Task ClearExpiredPayloadsAsync(Guid organizationId, Guid actorId, DateTimeOffset now, CancellationToken ct) =>
        Scoped(organizationId, actorId).Where(b => b.Payload != null && b.ExpiresAt <= now)
            .ExecuteUpdateAsync(b => b.SetProperty(batch => batch.Payload, (byte[]?)null), ct);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

internal sealed class ExcelPreviewProtection(IDataProtectionProvider provider) : IExcelPreviewProtection
{
    private ITimeLimitedDataProtector For(ExcelImportBatch batch) => provider.CreateProtector(
        "Organizations.EmployeeImport.v1", batch.OrganizationId.ToString(), batch.ActorId.ToString(), batch.Id.ToString())
        .ToTimeLimitedDataProtector();

    public byte[] Protect(ExcelImportBatch batch, ExcelRawRow[] rows) =>
        For(batch).Protect(JsonSerializer.SerializeToUtf8Bytes(rows), batch.ExpiresAt);

    public ExcelRawRow[] Unprotect(ExcelImportBatch batch)
    {
        try { return JsonSerializer.Deserialize<ExcelRawRow[]>(For(batch).Unprotect(batch.Payload!))!; }
        catch (CryptographicException) { throw new ExcelImportException("excel.preview_unavailable", 409); }
    }
}
