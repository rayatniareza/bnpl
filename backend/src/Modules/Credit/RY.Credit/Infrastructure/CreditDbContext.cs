using Microsoft.EntityFrameworkCore;
using RY.Credit.Application;
using RY.Credit.Domain;
using System.Text;

namespace RY.Credit.Infrastructure;

internal sealed partial class CreditDbContext(DbContextOptions<CreditDbContext> options) : DbContext(options), ICreditStore
{
    internal DbSet<CreditFacility> Facilities => Set<CreditFacility>();
    internal DbSet<CreditReservation> Reservations => Set<CreditReservation>();
    internal DbSet<CreditMovement> Movements => Set<CreditMovement>();
    internal DbSet<CreditDraw> Draws => Set<CreditDraw>();
    internal DbSet<CreditOperation> Operations => Set<CreditOperation>();
    internal DbSet<CreditAdjustment> Adjustments => Set<CreditAdjustment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(CreditModule.Schema);
        var facilities = builder.Entity<CreditFacility>();
        facilities.ToTable("facilities", t =>
        {
            t.HasCheckConstraint("ck_facility_capacity", "credit_limit_rial >= 0 AND utilized_amount_rial >= 0 AND reserved_amount_rial >= 0 AND blocked_amount_rial >= 0 AND (CASE WHEN is_revolving THEN consumed_amount_rial = 0 ELSE consumed_amount_rial >= utilized_amount_rial END) AND (CASE WHEN is_revolving THEN utilized_amount_rial ELSE consumed_amount_rial END)::numeric + reserved_amount_rial + blocked_amount_rial <= credit_limit_rial");
            t.HasCheckConstraint("ck_facility_organization", "num_nonnulls(organization_id, employee_membership_id, organization_program_id, organization_contract_id) IN (0, 4)");
            t.HasCheckConstraint("ck_facility_state", "status BETWEEN 1 AND 6 AND concurrency_version > 0 AND (expires_at_utc IS NULL OR expires_at_utc > activated_at_utc) AND (status <> 5 OR (utilized_amount_rial = 0 AND reserved_amount_rial = 0 AND blocked_amount_rial = 0))");
        });
        facilities.Ignore(x => x.Position);
        facilities.Property(x => x.FacilityNumber).HasMaxLength(40);
        facilities.Property(x => x.ConcurrencyVersion).IsConcurrencyToken();
        facilities.HasIndex(x => x.FacilityNumber).IsUnique();
        facilities.HasIndex(x => x.SourceApplicationId).IsUnique();
        facilities.HasIndex(x => x.CustomerId);
        facilities.HasIndex(x => x.OrganizationId);
        facilities.HasIndex(x => x.OrganizationProgramId);
        facilities.HasIndex(x => x.OrganizationContractId);
        facilities.HasIndex(x => new { x.Status, x.ExpiresAtUtc });

        var reservations = builder.Entity<CreditReservation>();
        reservations.ToTable("reservations", t =>
        {
            t.HasCheckConstraint("ck_reservation_amounts", "reserved_principal_rial > 0 AND immediate_payment_rial >= 0 AND reserved_principal_rial::numeric + immediate_payment_rial = purchase_amount_rial");
            t.HasCheckConstraint("ck_reservation_state", "status BETWEEN 1 AND 5 AND concurrency_version > 0 AND expires_at_utc > created_at_utc AND ((status = 2 AND draw_id IS NOT NULL AND captured_at_utc IS NOT NULL AND capture_reference IS NOT NULL) OR (status <> 2 AND draw_id IS NULL AND captured_at_utc IS NULL)) AND ((status IN (3, 4) AND released_at_utc IS NOT NULL) OR (status NOT IN (3, 4) AND released_at_utc IS NULL))");
        });
        reservations.Property(x => x.ReservationNumber).HasMaxLength(40);
        reservations.Property(x => x.SourceModule).HasMaxLength(32);
        reservations.Property(x => x.SourceReferenceId).HasMaxLength(128);
        reservations.Property(x => x.IdempotencyKey).HasMaxLength(128);
        reservations.Property(x => x.CaptureReference).HasMaxLength(128);
        reservations.Property(x => x.PaymentConfirmationReference).HasMaxLength(128);
        reservations.Property(x => x.ConcurrencyVersion).IsConcurrencyToken();
        reservations.HasIndex(x => x.ReservationNumber).IsUnique();
        reservations.HasIndex(x => new { x.SourceModule, x.SourceReferenceId }).IsUnique();
        reservations.HasIndex(x => x.CaptureReference).IsUnique();
        reservations.HasIndex(x => x.PaymentConfirmationReference).IsUnique();
        reservations.HasIndex(x => new { x.Status, x.ExpiresAtUtc, x.Id });
        reservations.HasIndex(x => x.CustomerId);
        reservations.HasOne<CreditFacility>().WithMany().HasForeignKey(x => x.FacilityId).OnDelete(DeleteBehavior.Restrict);

        var draws = builder.Entity<CreditDraw>();
        draws.ToTable("draws", t => t.HasCheckConstraint("ck_draw_principal", "captured_principal_rial > 0 AND remaining_principal_rial >= 0 AND reversed_principal_rial >= 0 AND remaining_principal_rial::numeric + reversed_principal_rial <= captured_principal_rial AND concurrency_version > 0"));
        draws.Property(x => x.CaptureReference).HasMaxLength(128);
        draws.Property(x => x.ConcurrencyVersion).IsConcurrencyToken();
        draws.HasIndex(x => x.ReservationId).IsUnique();
        draws.HasIndex(x => x.CaptureReference).IsUnique();
        draws.HasOne<CreditFacility>().WithMany().HasForeignKey(x => x.FacilityId).OnDelete(DeleteBehavior.Restrict);
        draws.HasOne<CreditReservation>().WithMany().HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Restrict);

        var movements = builder.Entity<CreditMovement>();
        movements.Ignore(x => x.Before);
        movements.Ignore(x => x.After);
        movements.ToTable("movements", t => t.HasCheckConstraint("ck_movement_sequence", "sequence_number > 0 AND amount_rial >= 0"));
        movements.Property(x => x.MovementType).HasMaxLength(48);
        movements.Property(x => x.SourceModule).HasMaxLength(32);
        movements.Property(x => x.SourceReferenceId).HasMaxLength(128);
        movements.Property(x => x.IdempotencyKey).HasMaxLength(128);
        movements.Property(x => x.ReasonCode).HasMaxLength(128);
        movements.Property(x => x.CorrelationId).HasMaxLength(128);
        movements.HasIndex(x => new { x.FacilityId, x.SequenceNumber }).IsUnique();
        movements.HasOne<CreditFacility>().WithMany().HasForeignKey(x => x.FacilityId).OnDelete(DeleteBehavior.Restrict);

        var operations = builder.Entity<CreditOperation>();
        operations.ToTable("operations");
        operations.HasKey(x => new { x.Scope, x.IdempotencyKey });
        operations.Property(x => x.Scope).HasMaxLength(128);
        operations.Property(x => x.IdempotencyKey).HasMaxLength(128);
        operations.Property(x => x.Fingerprint).HasMaxLength(64);
        operations.Property(x => x.BusinessReference).HasMaxLength(128);
        operations.Property(x => x.ResponseJson).HasColumnType("jsonb");
        operations.HasIndex(x => new { x.Scope, x.BusinessReference }).IsUnique();

        var adjustments = builder.Entity<CreditAdjustment>();
        adjustments.ToTable("adjustments", t =>
        {
            t.HasCheckConstraint("ck_adjustment_amount", "amount_rial > 0 AND action IN (1, 2) AND status BETWEEN 1 AND 3 AND concurrency_version > 0");
            t.HasCheckConstraint("ck_adjustment_separation", "(approved_by IS NULL OR approved_by <> requested_by) AND (status <> 2 OR (approved_by IS NOT NULL AND approved_at_utc IS NOT NULL))");
        });
        adjustments.Property(x => x.Reason).HasMaxLength(128);
        adjustments.Property(x => x.ConcurrencyVersion).IsConcurrencyToken();
        adjustments.HasOne<CreditFacility>().WithMany().HasForeignKey(x => x.FacilityId).OnDelete(DeleteBehavior.Restrict);

        foreach (var entity in builder.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties())
            {
                var name = new StringBuilder();
                foreach (var c in property.Name)
                {
                    if (name.Length > 0 && char.IsUpper(c)) name.Append('_');
                    name.Append(char.ToLowerInvariant(c));
                }
                property.SetColumnName(name.ToString());
            }
        ConfigureApplications(builder);
    }

    partial void ConfigureApplications(ModelBuilder builder);

    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
