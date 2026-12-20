using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RY.Organizations.Application;
using RY.Organizations.Domain;
using System.Transactions;

namespace RY.Organizations.Infrastructure;

internal sealed partial class OrganizationsDbContext(DbContextOptions<OrganizationsDbContext> options) : DbContext(options), IOrganizationsStore
{
    internal DbSet<Organization> Organizations => Set<Organization>();
    internal DbSet<OrganizationAgreement> Agreements => Set<OrganizationAgreement>();
    internal DbSet<OrganizationProgram> Programs => Set<OrganizationProgram>();
    internal DbSet<EmployeeMembership> Employees => Set<EmployeeMembership>();
    IQueryable<Organization> IOrganizationsStore.Organizations => Organizations;
    IQueryable<OrganizationAgreement> IOrganizationsStore.Agreements => Agreements;
    IQueryable<OrganizationProgram> IOrganizationsStore.Programs => Programs;
    IQueryable<EmployeeMembership> IOrganizationsStore.Employees => Employees;
    public IQueryable<OrganizationHistory> History => Set<OrganizationHistory>().AsNoTracking();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(OrganizationsModule.Schema);
        builder.HasSequence<long>("organization_numbers");
        var org = Map<Organization>(builder, "organizations");
        org.Property(x => x.Number).HasMaxLength(24);
        org.HasIndex(x => x.Number).IsUnique();
        org.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        org.HasIndex(x => x.Status);
        org.Property(x => x.VerificationStatus).HasMaxLength(24);
        var profile = org.ComplexProperty(x => x.Profile);
        profile.Property(x => x.NationalIdentifier).HasColumnName("national_identifier").HasMaxLength(11);
        profile.Property(x => x.LegalName).HasMaxLength(160);
        profile.Property(x => x.DisplayName).HasMaxLength(160);
        IndexComplexKey(org, "national_identifier_key", "national_identifier");

        var agreement = Map<OrganizationAgreement>(builder, "agreements");
        agreement.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        agreement.HasIndex(x => new { x.OrganizationId, x.ContractNumber, x.Revision }).IsUnique();
        agreement.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        agreement.Property(x => x.ContractNumber).HasMaxLength(32);
        agreement.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        var agreementTerms = agreement.ComplexProperty(x => x.Terms);
        agreementTerms.Ignore(x => x.Valid);
        agreementTerms.Property(x => x.GuaranteeType).HasConversion<string>().HasMaxLength(32);
        agreementTerms.Property(x => x.RepaymentResponsibility).HasConversion<string>().HasMaxLength(16);
        agreementTerms.Property(x => x.FundingResponsibility).HasConversion<string>().HasMaxLength(16);

        var program = Map<OrganizationProgram>(builder, "programs");
        program.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        program.HasOne<OrganizationAgreement>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.OrganizationContractId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        program.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        program.ComplexProperty(x => x.Terms).Property(x => x.ProgramCode).HasColumnName("program_code").HasMaxLength(32);
        IndexComplexKey(program, "program_code_key", "program_code", scoped: true);

        var employee = Map<EmployeeMembership>(builder, "employees");
        employee.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        employee.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        employee.Property(x => x.MembershipStatus).HasConversion<string>().HasMaxLength(24);
        employee.Property(x => x.LinkingStatus).HasConversion<string>().HasMaxLength(32);
        employee.Ignore(x => x.CanInvite);
        var employeeProfile = employee.ComplexProperty(x => x.Profile);
        employeeProfile.Property(x => x.EmployeeNumber).HasColumnName("employee_number").HasMaxLength(32);
        employeeProfile.Property(x => x.Mobile).HasColumnName("mobile").HasMaxLength(13);
        employeeProfile.Property(x => x.NationalId).HasColumnName("national_id").HasMaxLength(10);
        employeeProfile.Property(x => x.ProgramId).HasColumnName("program_id");
        const string live = "membership_status <> 'Terminated'";
        IndexComplexKey(employee, "employee_number_key", "employee_number", scoped: true, live);
        IndexComplexKey(employee, "mobile_key", "mobile", scoped: true, live);
        IndexComplexKey(employee, "national_id_key", "national_id", scoped: true, live);
        employee.HasIndex(x => new { x.OrganizationId, x.CustomerId }).IsUnique().HasFilter(live + " AND customer_id IS NOT NULL");
        employee.HasIndex(x => x.CustomerId);
        employee.HasIndex(x => x.LinkingStatus);

        var history = builder.Entity<OrganizationHistory>().ToTable("history");
        history.HasKey(x => x.Id);
        history.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<EmployeeMembership>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        history.HasIndex(x => new { x.OrganizationId, x.OccurredAtUtc });
        history.Property(x => x.Action).HasMaxLength(64);
        history.Property(x => x.ReasonCode).HasMaxLength(64);
        ConfigureExcel(builder);

        foreach (var entity in builder.Model.GetEntityTypes().Where(x => x.ClrType.Namespace is
            "RY.Organizations.Domain" or "RY.Organizations.Application"))
        {
            foreach (var property in entity.GetProperties())
                property.SetColumnName(Snake(property.Name));
            foreach (var complex in entity.GetComplexProperties())
                foreach (var property in complex.ComplexType.GetProperties())
                    if (property.FindAnnotation("Relational:ColumnName") is null)
                        property.SetColumnName(Snake(complex.Name + property.Name));
        }
    }

    partial void ConfigureExcel(ModelBuilder builder);

    private static EntityTypeBuilder<T> Map<T>(ModelBuilder builder, string table) where T : OrganizationRecord
    {
        var entity = builder.Entity<T>().HasBaseType((Type?)null).ToTable(table);
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Version).IsConcurrencyToken();
        return entity;
    }

    // EF cannot put a complex member in an index; generated aliases provide database uniqueness.
    private static void IndexComplexKey<T>(EntityTypeBuilder<T> entity, string key, string column,
        bool scoped = false, string? predicate = null) where T : OrganizationRecord
    {
        entity.Property<string?>(key).HasComputedColumnSql(column, stored: true);
        var index = entity.HasIndex(scoped ? ["OrganizationId", key] : [key]).IsUnique();
        if (predicate is not null) index.HasFilter(predicate);
    }

    private static string Snake(string value) => string.Concat(value.Select((c, i) =>
        char.IsUpper(c) ? (i == 0 ? "" : "_") + char.ToLowerInvariant(c) : c.ToString()));

    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
    public Task<T?> SingleAsync<T>(IQueryable<T> query, CancellationToken ct) where T : class => query.SingleOrDefaultAsync(ct);
    public Task<T[]> ListAsync<T>(IQueryable<T> query, CancellationToken ct) => query.ToArrayAsync(ct);
    public Task<bool> AnyAsync<T>(IQueryable<T> query, CancellationToken ct) => query.AnyAsync(ct);
    public Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken ct) => query.CountAsync(ct);
    public void Stage(OrganizationRecord entity) => Add(entity);
    public void Record(OrganizationHistory entry) => Add(entry);

    public Task LockOrganizationAsync(Guid id, CancellationToken ct) => LockAsync(31301, id.ToString(), ct);
    public Task LockRegistrationAsync(string nationalIdentifier, CancellationToken ct) => LockAsync(31302, nationalIdentifier, ct);

    private Task LockAsync(int partition, string key, CancellationToken ct)
    {
        if (Transaction.Current is null) throw new InvalidOperationException("Organization writes require a local transaction.");
        return Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({partition}, hashtext({key}))", ct);
    }

    public Task<long> NextNumberAsync(CancellationToken ct) => Database
        .SqlQueryRaw<long>("SELECT nextval('organizations.organization_numbers') AS \"Value\"").SingleAsync(ct);
}
