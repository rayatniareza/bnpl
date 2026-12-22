using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RY.Credit.Contracts;
using RY.Credit.Domain;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine
{
    private const string Checkout = "Checkout";

    // Only the server-side checkout handler supplies these IDs. This cannot authorize a draw.
    public async Task ProtectPaymentAsync(Guid reservationId, Guid customerId, Guid orderId, Guid paymentId, CancellationToken ct)
    {
        MutationAllowed(trusted: false);
        if (System.Transactions.Transaction.Current is null || paymentId == Guid.Empty) throw Invalid();
        var (facility, reservation) = await LockReservation(await Reservation(reservationId, customerId, ct), ct);
        var reference = orderId.ToString("N");
        if (reservation.SourceModule != Checkout || reservation.SourceReferenceId != reference ||
            reservation.Status != ReservationStatus.Active || reservation.ExpiresAtUtc <= Now || reservation.ImmediatePaymentRial <= 0)
            throw Error("reservation_not_capturable");
        reservation.Status = ReservationStatus.PendingResolution;
        reservation.PaymentConfirmationReference = paymentId.ToString("N");
        reservation.CaptureReference = reference;
        reservation.ConcurrencyVersion = checked(reservation.ConcurrencyVersion + 1);
        await Move(facility, facility.Position, "ReservationPendingResolution", 0, Checkout, reference,
            $"hold:{paymentId:N}", "payment_initiated", null, Now, ct);
        await db.SaveChangesAsync(ct);
    }

    public Task<ReservationView> ReserveAsync(ReserveCredit command, CancellationToken ct = default)
    {
        MutationAllowed(trusted: true);
        if (command.PurchaseAmountRial <= 0 || command.MerchantId == Guid.Empty || command.TerminalId == Guid.Empty) throw Invalid();
        var reference = Token(command.SourceReferenceId);
        return Operation<ReservationView>("checkout.reserve", command.IdempotencyKey, reference, command, async () =>
        {
            var snapshot = await Facility(command.FacilityId, command.CustomerId, ct);
            var rules = await CurrentRules(snapshot, true, ct, command.MerchantId, command.TerminalId, command.PurchaseAmountRial);
            await LockScopes(snapshot, ct);
            var f = await MutableFacility(snapshot.Id, ct);
            var now = Now;
            if (f.Status != FacilityStatus.Active || f.ExpiresAtUtc <= now) throw Error("facility_not_active");
            var immediate = (long)((Int128)command.PurchaseAmountRial * rules.Product.InitialPaymentBasisPoints / 10_000);
            var principal = command.PurchaseAmountRial - immediate;
            if (principal <= 0 || immediate < 0) throw Error("product_terms_mismatch");
            if (principal > await Headroom(f, rules, ct)) throw Error("insufficient_credit");
            var expiry = now.AddSeconds(Math.Clamp(Setting("Credit:ReservationDurationSeconds", 900), 1, 86_400));
            if (f.ExpiresAtUtc is { } end && end < expiry) expiry = end;
            var id = Guid.NewGuid();
            var reservation = new CreditReservation { Id = id, ReservationNumber = $"RY-RS-{id:N}", FacilityId = f.Id,
                CustomerId = f.CustomerId, MerchantId = command.MerchantId, TerminalId = command.TerminalId,
                ProductVersionId = f.ProductVersionId, SourceModule = Checkout, SourceReferenceId = reference,
                IdempotencyKey = command.IdempotencyKey, PurchaseAmountRial = command.PurchaseAmountRial,
                ImmediatePaymentRial = immediate, ReservedPrincipalRial = principal, CreatedAtUtc = now, ExpiresAtUtc = expiry,
                Status = ReservationStatus.Active };
            db.Reservations.Add(reservation);
            await Move(f, f.Position with { Reserved = checked(f.ReservedAmountRial + principal) }, "Reserved", principal,
                Checkout, reference, command.IdempotencyKey, "checkout_reserve", null, now, ct);
            return View(reservation);
        }, ct);
    }

    private int Setting(string key, int fallback) => settings.GetValue(key, fallback);

    private async Task<CreditReservation> Reservation(Guid id, Guid owner, CancellationToken ct) =>
        await db.Reservations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == owner, ct) ?? throw Missing();

    private async Task<(CreditFacility Facility, CreditReservation Reservation)> LockReservation(CreditReservation snapshot, CancellationToken ct)
    {
        var f = await Facility(snapshot.FacilityId, snapshot.CustomerId, ct);
        await LockScopes(f, ct);
        await Lock($"reservation:{snapshot.Id:N}", ct);
        var row = await db.Reservations.SingleAsync(x => x.Id == snapshot.Id, ct);
        await db.Entry(row).ReloadAsync(ct);
        return (await MutableFacility(f.Id, ct), row);
    }

    public async Task<ReservationView?> GetReservationAsync(Guid reservationId, Guid customerId, CancellationToken ct = default)
    {
        var row = await db.Reservations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == reservationId && x.CustomerId == customerId, ct);
        if (row is { Status: ReservationStatus.Active } && row.ExpiresAtUtc <= Now)
            return View(row) with { Status = "Expired" };
        return row is null ? null : View(row);
    }

    public Task<ReservationView> ReleaseAsync(ReleaseCredit command, CancellationToken ct = default)
    {
        MutationAllowed(trusted: true);
        return Operation<ReservationView>("checkout.release", command.IdempotencyKey, null, command, async () =>
        {
            var (f, r) = await LockReservation(await Reservation(command.ReservationId, command.CustomerId, ct), ct);
            if (r.Status is ReservationStatus.Released or ReservationStatus.Expired) return View(r);
            if (r.Status != ReservationStatus.Active) throw Error("reservation_not_releasable");
            var now = Now;
            await ReleaseReservation(f, r, r.ExpiresAtUtc <= now, command.IdempotencyKey, now, ct);
            return View(r);
        }, ct);
    }

    private async Task ReleaseReservation(CreditFacility f, CreditReservation r, bool expired, string key, DateTimeOffset now, CancellationToken ct)
    {
        r.Status = expired ? ReservationStatus.Expired : ReservationStatus.Released;
        r.ReleasedAtUtc = now;
        r.ConcurrencyVersion = checked(r.ConcurrencyVersion + 1);
        await Move(f, f.Position with { Reserved = checked(f.ReservedAmountRial - r.ReservedPrincipalRial) },
            expired ? "ReservationExpired" : "ReservationReleased", r.ReservedPrincipalRial, expired ? "CreditExpiry" : Checkout,
            r.Id.ToString("N"), key, expired ? "reservation_expired" : "checkout_release", null, now, ct);
    }

    public async Task<int> ExpireAsync(int batchSize, CancellationToken ct = default)
    {
        MutationAllowed(trusted: true);
        if (TransactionCurrent()) throw new InvalidOperationException("Batch expiry requires an independent transaction per reservation.");
        if (batchSize is < 1 or > 1000) throw Invalid();
        var now = Now;
        var overdue = await db.Reservations.AsNoTracking().Where(x => x.Status == ReservationStatus.Active && x.ExpiresAtUtc <= now)
            .OrderBy(x => x.ExpiresAtUtc).ThenBy(x => x.Id).Take(batchSize).ToArrayAsync(ct);
        var expired = 0;
        foreach (var snapshot in overdue)
        {
            if (await Transaction(async () =>
                {
                    var (f, r) = await LockReservation(snapshot, ct);
                    var at = Now;
                    if (r.Status != ReservationStatus.Active || r.ExpiresAtUtc > at) return false;
                    await ReleaseReservation(f, r, true, $"expiry:{r.Id:N}", at, ct);
                    await db.SaveChangesAsync(ct);
                    return true;
                })) expired++;
        }
        return expired;
    }
}
