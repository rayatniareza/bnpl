using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using RY.Credit.Contracts;
using RY.Credit.Domain;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine
{
    public async Task<CreditReconciliationSnapshot> SnapshotAsync(CancellationToken ct = default)
    {
        var facilities = await db.Facilities.AsNoTracking().Where(f => f.OrganizationId != null)
            .Select(f => new { OrganizationId = f.OrganizationId!.Value, f.OrganizationProgramId, f.CreditLimitRial,
                f.UtilizedAmountRial, f.ReservedAmountRial, f.BlockedAmountRial }).ToArrayAsync(ct);
        static long Sum(IEnumerable<long> values) => values.Aggregate(0L, (total, value) => checked(total + value));
        static OrganizationCreditExposure Exposure(string scope, Guid organizationId, Guid? programId,
            IEnumerable<(long Limit, long Utilized, long Reserved, long Blocked)> rows)
        {
            var positions = rows.ToArray();
            return new(scope, organizationId, programId, positions.LongLength,
                Sum(positions.Select(x => x.Limit)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Sum(positions.Select(x => x.Utilized)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Sum(positions.Select(x => x.Reserved)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Sum(positions.Select(x => x.Blocked)).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        var exposureRows = facilities.Select(x => (x.OrganizationId, x.OrganizationProgramId, Limit: x.CreditLimitRial,
            Utilized: x.UtilizedAmountRial, Reserved: x.ReservedAmountRial, Blocked: x.BlockedAmountRial)).ToArray();
        var exposures = new List<OrganizationCreditExposure>();
        foreach (var organization in exposureRows.GroupBy(x => x.OrganizationId).OrderBy(x => x.Key))
        {
            exposures.Add(Exposure("Organization", organization.Key, null, organization.Select(x => (x.Limit, x.Utilized, x.Reserved, x.Blocked))));
            foreach (var program in organization.Where(x => x.OrganizationProgramId.HasValue)
                .GroupBy(x => x.OrganizationProgramId).OrderBy(x => x.Key))
                exposures.Add(Exposure("OrganizationProgram", organization.Key, program.Key,
                    program.Select(x => (x.Limit, x.Utilized, x.Reserved, x.Blocked))));
        }
        var integrity = await VerifyAsync(null, ct);
        var movements = await db.Movements.AsNoTracking().LongCountAsync(ct);
        return new(integrity, movements, exposures.ToArray());
    }

    public async Task<IntegrityView> VerifyAsync(Guid? facilityId = null, CancellationToken ct = default)
    {
        // One SQL statement for the projection and related histories, so concurrent commits cannot produce a false mismatch.
        var snapshots = await db.Facilities.AsNoTracking().Where(f => facilityId == null || f.Id == facilityId)
            .Select(f => new
            {
                Facility = f,
                Journal = db.Movements.Where(m => m.FacilityId == f.Id).OrderBy(m => m.SequenceNumber).ToArray(),
                Reserved = db.Reservations.Where(r => r.FacilityId == f.Id && (r.Status == ReservationStatus.Active || r.Status == ReservationStatus.PendingResolution))
                    .Sum(r => (decimal)r.ReservedPrincipalRial),
                Utilized = db.Draws.Where(d => d.FacilityId == f.Id).Sum(d => (decimal)d.RemainingPrincipalRial),
                Consumed = db.Draws.Where(d => d.FacilityId == f.Id).Sum(d => (decimal)d.CapturedPrincipalRial - d.ReversedPrincipalRial),
                InvalidDrawCount = db.Draws.Count(d => d.FacilityId == f.Id && !db.Reservations.Any(r => r.Id == d.ReservationId &&
                    r.Status == ReservationStatus.Captured && r.FacilityId == f.Id && r.CustomerId == f.CustomerId &&
                    d.CustomerId == f.CustomerId && r.DrawId == d.Id && r.ReservedPrincipalRial == d.CapturedPrincipalRial && r.CaptureReference == d.CaptureReference))
            }).AsSingleQuery().ToArrayAsync(ct);
        if (facilityId is not null && snapshots.Length == 0) throw Missing();
        var findings = ImmutableArray.CreateBuilder<IntegrityFinding>();
        foreach (var snapshot in snapshots)
        {
            var f = snapshot.Facility;
            var last = new Position(0, 0, 0, 0, 0, FacilityStatus.PendingActivation);
            long sequence = 0;
            foreach (var movement in snapshot.Journal)
            {
                if (movement.SequenceNumber != ++sequence || movement.Before != last ||
                    (sequence == 1) != (movement.MovementType == "FacilityActivated") || !ValidMovement(movement, f.IsRevolving))
                    findings.Add(new(f.Id, "movement_chain_invalid", movement.SequenceNumber));
                last = movement.After;
            }
            if (sequence == 0 || last != f.Position || sequence != f.ConcurrencyVersion) findings.Add(new(f.Id, "facility_projection_mismatch"));
            if (snapshot.Reserved != f.ReservedAmountRial) findings.Add(new(f.Id, "reservation_projection_mismatch"));
            if (snapshot.Utilized != f.UtilizedAmountRial || (!f.IsRevolving && snapshot.Consumed != f.ConsumedAmountRial) || snapshot.InvalidDrawCount != 0)
                findings.Add(new(f.Id, "draw_projection_mismatch"));
        }
        return new(Now, snapshots.Length, findings.Count == 0, findings.ToImmutable());
    }

    private static bool ValidMovement(CreditMovement m, bool revolving)
    {
        try { _ = m.After.Available(revolving); }
        catch (CreditOperationException) { return false; }
        var a = m.AmountRial;
        var before = m.Before;
        var after = m.After;
        if (a < 0 || !Enum.IsDefined(after.Status)) return false;
        if (m.MovementType == "FacilityActivated") return a > 0 && after == (before with { Limit = a, Status = FacilityStatus.Active });
        if (m.MovementType is "FacilityFrozen" or "FacilityUnfrozen" or "FacilitySuspended" or "FacilityReactivated" or "FacilityExpired" or "FacilityClosed" or "ReservationPendingResolution")
        {
            var target = m.MovementType switch
            {
                "FacilityFrozen" => FacilityStatus.Frozen, "FacilityUnfrozen" or "FacilityReactivated" => FacilityStatus.Active,
                "FacilitySuspended" => FacilityStatus.Suspended, "FacilityExpired" => FacilityStatus.Expired,
                "FacilityClosed" => FacilityStatus.Closed, _ => before.Status
            };
            return a == 0 && after == (before with { Status = target });
        }
        if (a == 0 || after.Status != before.Status) return false;
        var delta = (after.Limit - before.Limit, after.Utilized - before.Utilized, after.Reserved - before.Reserved,
            after.Blocked - before.Blocked, after.Consumed - before.Consumed);
        return m.MovementType switch
        {
            "LimitIncreased" => delta == (a, 0L, 0L, 0L, 0L), "LimitDecreased" => delta == (-a, 0L, 0L, 0L, 0L),
            "Reserved" => delta == (0L, 0L, a, 0L, 0L), "ReservationReleased" or "ReservationExpired" => delta == (0L, 0L, -a, 0L, 0L),
            "ReservationCaptured" => delta == (0L, a, -a, 0L, revolving ? 0L : a),
            "PrincipalRestored" => delta == (0L, -a, 0L, 0L, 0L), "DrawReversed" => delta == (0L, -a, 0L, 0L, revolving ? 0L : -a),
            "AmountBlocked" => delta == (0L, 0L, 0L, a, 0L), "AmountUnblocked" => delta == (0L, 0L, 0L, -a, 0L), _ => false
        };
    }
}
