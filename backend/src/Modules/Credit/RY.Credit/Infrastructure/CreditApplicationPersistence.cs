using System.Globalization;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using RY.Credit.Application;
using RY.Credit.Domain;

namespace RY.Credit.Infrastructure;

internal sealed partial class CreditDbContext
{
    partial void ConfigureApplications(ModelBuilder builder) => CreditApplicationPersistence.Configure(builder);
}

internal sealed class CreditApplicationPersistence(CreditDbContext db) : IApplicationStore
{
    public IQueryable<CreditApplication> Applications => db.Set<CreditApplication>().AsNoTracking();

    public async Task<CreditApplication?> FindAsync(Guid id, Guid? customerId, bool forUpdate, CancellationToken ct)
    {
        if (forUpdate)
        {
            if (Transaction.Current is null) throw new InvalidOperationException("Application mutations require a local transaction.");
            // Apply the customer predicate to both queries; unrelated callers must not lock or observe this aggregate.
            if (customerId is { } owner)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM credit.applications WHERE id = {id} AND customer_id = {owner} FOR UPDATE", ct);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM credit.applications WHERE id = {id} FOR UPDATE", ct);
        }
        var source = forUpdate ? db.Set<CreditApplication>() : Applications;
        return await source.Include(x => x.History).SingleOrDefaultAsync(x => x.Id == id &&
            (customerId == null || x.CustomerId == customerId), ct);
    }

    public Task<T[]> ListAsync<T>(IQueryable<T> query, CancellationToken ct) => query.ToArrayAsync(ct);
    public Task<int> CountAsync(IQueryable<CreditApplication> query, CancellationToken ct) => query.CountAsync(ct);

    public async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var value = await db.Database.SqlQuery<long>($"SELECT nextval('credit.application_number') AS \"Value\"").SingleAsync(ct);
        return "RY-CA-" + value.ToString("D8", CultureInfo.InvariantCulture);
    }

    public void Add(CreditApplication application) => db.Set<CreditApplication>().Add(application);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    internal static void Configure(ModelBuilder builder)
    {
        builder.HasSequence<long>("application_number", CreditModule.Schema);
        var application = builder.Entity<CreditApplication>();
        application.ToTable("applications", t =>
        {
            t.HasCheckConstraint("ck_credit_application_amounts", "requested_amount_rial > 0 AND " +
                "(recommended_amount_rial IS NULL OR recommended_amount_rial >= 0) AND " +
                "(maximum_eligible_amount_rial IS NULL OR maximum_eligible_amount_rial >= 0) AND " +
                "(approved_amount_rial IS NULL OR (approved_amount_rial > 0 AND approved_amount_rial <= requested_amount_rial AND " +
                "maximum_eligible_amount_rial IS NOT NULL AND approved_amount_rial <= maximum_eligible_amount_rial))");
            t.HasCheckConstraint("ck_credit_application_scope",
                "(type = 'Individual' AND scope_organization_id = '00000000-0000-0000-0000-000000000000' AND " +
                "employee_membership_id IS NULL AND organization_program_id IS NULL AND organization_contract_id IS NULL) OR " +
                "(type = 'Corporate' AND scope_organization_id <> '00000000-0000-0000-0000-000000000000' AND " +
                "employee_membership_id IS NOT NULL AND organization_program_id IS NOT NULL)");
            t.HasCheckConstraint("ck_credit_application_decision",
                "(status IN ('Approved', 'Activated')) = (approved_amount_rial IS NOT NULL) OR status = 'Expired'");
            t.HasCheckConstraint("ck_credit_application_activation", "(status = 'Activated') = (facility_id IS NOT NULL)");
        });
        application.HasKey(x => x.Id);
        application.Ignore(x => x.OrganizationId);
        application.Property(x => x.Id).ValueGeneratedNever();
        application.Property(x => x.Version).IsConcurrencyToken();
        application.Property(x => x.RequiresMaximumEligibleAmount).HasDefaultValue(false);
        application.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
        application.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        application.Property(x => x.ApplicationNumber).HasMaxLength(30);
        application.Property(x => x.ReasonCode).HasMaxLength(80);
        application.Property(x => x.InternalNotes).HasMaxLength(2000);
        application.Property(x => x.CustomerVisibleMessage).HasMaxLength(1000);
        application.HasIndex(x => x.ApplicationNumber).IsUnique();
        application.HasIndex(x => x.FacilityId).IsUnique();
        application.HasIndex(x => new { x.CustomerId, x.ProductId, x.ScopeOrganizationId }).IsUnique()
            .HasFilter("status IN ('Draft', 'Submitted', 'Assessing', 'PendingReview', 'InformationRequested', 'Approved')");
        application.HasIndex(x => new { x.Status, x.CreatedAtUtc, x.Id });
        application.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc, x.Id });
        application.HasMany(x => x.History).WithOne().HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Restrict);

        var history = builder.Entity<ApplicationHistory>().ToTable("application_history");
        history.HasKey(x => new { x.ApplicationId, x.Version });
        history.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        history.Property(x => x.Action).HasMaxLength(40);
        history.Property(x => x.ReasonCode).HasMaxLength(80);
        history.Property(x => x.InternalNotes).HasMaxLength(2000);
        history.Property(x => x.CustomerVisibleMessage).HasMaxLength(1000);
        foreach (var column in application.Metadata.GetProperties().Concat(history.Metadata.GetProperties()))
            column.SetColumnName(string.Concat(column.Name.Select((c, i) => char.IsUpper(c) && i > 0
                ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }
}
