using Microsoft.EntityFrameworkCore;
using RY.Customers.Application;
using RY.Customers.Domain;

namespace RY.Customers.Infrastructure;

internal sealed partial class CustomersDbContext
{
    private const int FollowUpHistoryLimit = 100;

    private static void ConfigureFollowUps(ModelBuilder model)
    {
        var request = model.Entity<KycFollowUp>().ToTable("kyc_follow_ups", table =>
            table.HasCheckConstraint("ck_kyc_follow_ups_version", "version > 0"));
        request.HasKey(x => x.TrackingReference);
        request.Property(x => x.TrackingReference).ValueGeneratedNever();
        request.Property(x => x.ResolvedAt).IsConcurrencyToken();
        request.HasOne<KycApplication>().WithMany()
            .HasForeignKey(x => new { x.ApplicationId, x.CustomerId })
            .HasPrincipalKey(x => new { x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        request.HasIndex(x => new { x.ApplicationId, x.CustomerId, x.CreatedAt });
        request.HasIndex(x => new { x.ApplicationId, x.CustomerId }).IsUnique().HasFilter("resolved_at IS NULL");
        request.HasIndex(x => new { x.CustomerId, x.CreatedAt });
    }

    private IQueryable<KycFollowUp> FollowUps(Guid customerId, Guid applicationId) => Set<KycFollowUp>()
        .Where(x => x.ApplicationId == applicationId && x.CustomerId == customerId);

    public Task<FollowUpView[]> CustomerFollowUpsAsync(Guid customerId, Guid? currentApplicationId, CancellationToken ct) =>
        RecentFollowUps(Set<KycFollowUp>().AsNoTracking().Where(x => x.CustomerId == customerId)
            .OrderByDescending(x => x.ResolvedAt == null && x.ApplicationId == currentApplicationId)
            .ThenByDescending(x => x.ResolvedAt == null), ct);

    public Task<FollowUpView[]> FollowUpsAsync(Guid customerId, Guid applicationId, CancellationToken ct) =>
        RecentFollowUps(FollowUps(customerId, applicationId).AsNoTracking().OrderByDescending(x => x.ResolvedAt == null), ct);

    private static Task<FollowUpView[]> RecentFollowUps(IOrderedQueryable<KycFollowUp> query, CancellationToken ct) =>
        query.ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.TrackingReference).Take(FollowUpHistoryLimit)
            .Select(x => FollowUpView.For(x)).ToArrayAsync(ct);

    public Task<KycFollowUp?> FollowUpForUpdateAsync(Guid customerId, Guid applicationId, Guid trackingReference,
        CancellationToken ct) => FollowUps(customerId, applicationId).SingleOrDefaultAsync(x => x.TrackingReference == trackingReference, ct);

    public async Task<bool> TryCreateFollowUpAsync(KycFollowUp request, CancellationToken ct) =>
        // The customer transaction lock serializes validation with KYC changes. The partial unique index
        // is the final guard: assignment and document reviews advance Version, but not the case scope.
        await Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO customers.kyc_follow_ups (tracking_reference, application_id, customer_id, version, created_at)
            VALUES ({request.TrackingReference}, {request.ApplicationId}, {request.CustomerId}, {request.Version}, {request.CreatedAt})
            ON CONFLICT (application_id, customer_id) WHERE resolved_at IS NULL DO NOTHING
            """, ct) == 1;
}
