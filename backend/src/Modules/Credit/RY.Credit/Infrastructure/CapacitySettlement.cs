using Microsoft.EntityFrameworkCore;
using RY.Credit.Contracts;
using RY.Credit.Domain;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine
{
    public Task<ReservationView> CaptureAsync(CaptureCredit command, CancellationToken ct = default)
    {
        MutationAllowed(trusted: true);
        var reference = Token(command.CaptureReference);
        var paymentRef = command.PaymentConfirmationReference is null ? null : Token(command.PaymentConfirmationReference);
        return Operation<ReservationView>("checkout.capture", command.IdempotencyKey, null, command, async () =>
        {
            await Lock($"capture:{reference}", ct);
            if (await db.Reservations.AnyAsync(x => x.CaptureReference == reference && x.Id != command.ReservationId, ct))
                throw Error("duplicate_reference");
            if (paymentRef is not null && await db.Reservations.AnyAsync(x => x.PaymentConfirmationReference == paymentRef && x.Id != command.ReservationId, ct))
                throw Error("duplicate_reference");
            var snapshot = await Reservation(command.ReservationId, command.CustomerId, ct);
            var (f, r) = await LockReservation(snapshot, ct);
            var now = Now;
            if (r.Status == ReservationStatus.Captured) throw Error("duplicate_reference");
            if (r.Status is not (ReservationStatus.Active or ReservationStatus.PendingResolution) ||
                (r.Status == ReservationStatus.Active && r.ExpiresAtUtc <= now)) throw Error("reservation_not_capturable");
            if (r.ImmediatePaymentRial > 0 && paymentRef is null) throw Error("payment_confirmation_required");
            if (r.Status == ReservationStatus.PendingResolution && (r.CaptureReference != reference || r.PaymentConfirmationReference != paymentRef))
                throw Error("payment_reference_mismatch");
            var outcome = await payments.VerifyAsync(command, r.ImmediatePaymentRial, ct);
            if (outcome is null) throw Error("payment_confirmation_required");
            if (outcome == CreditPaymentOutcome.Failed)
            {
                r.CaptureReference = reference;
                r.PaymentConfirmationReference = paymentRef;
                await ReleaseReservation(f, r, r.ExpiresAtUtc <= now, command.IdempotencyKey, now, ct);
                return View(r);
            }
            if (outcome == CreditPaymentOutcome.Unknown)
            {
                if (r.Status == ReservationStatus.PendingResolution) return View(r);
                r.Status = ReservationStatus.PendingResolution;
                r.CaptureReference = reference;
                r.PaymentConfirmationReference = paymentRef;
                r.ConcurrencyVersion = checked(r.ConcurrencyVersion + 1);
                await Move(f, f.Position, "ReservationPendingResolution", 0, Checkout, reference, command.IdempotencyKey, "payment_unresolved", null, now, ct);
                return View(r);
            }
            if (outcome != CreditPaymentOutcome.Confirmed) throw Error("payment_confirmation_required");
            var principal = r.ReservedPrincipalRial;
            var draw = new CreditDraw { Id = Guid.NewGuid(), ReservationId = r.Id, FacilityId = f.Id, CustomerId = f.CustomerId,
                CaptureReference = reference, CapturedPrincipalRial = principal, RemainingPrincipalRial = principal, CapturedAtUtc = now };
            db.Draws.Add(draw);
            r.Status = ReservationStatus.Captured;
            r.DrawId = draw.Id;
            r.CaptureReference = reference;
            r.PaymentConfirmationReference = paymentRef;
            r.CapturedAtUtc = now;
            r.ConcurrencyVersion = checked(r.ConcurrencyVersion + 1);
            await Move(f, f.Position with { Reserved = checked(f.ReservedAmountRial - principal),
                Utilized = checked(f.UtilizedAmountRial + principal), Consumed = f.IsRevolving ? 0 : checked(f.ConsumedAmountRial + principal) },
                "ReservationCaptured", principal, Checkout, reference, command.IdempotencyKey, "checkout_capture", null, now, ct);
            return View(r);
        }, ct, paymentRef);
    }

    public Task<DrawView> RestoreAsync(RestoreCredit command, CancellationToken ct = default) => Restore(command, false, ct);

    public Task<ReservationView> ResolveLateReceiptAsync(CaptureCredit command, CancellationToken ct = default)
    {
        MutationAllowed(trusted: true);
        if (!TransactionCurrent()) throw Invalid();
        var reference = Token(command.CaptureReference);
        var paymentRef = Token(command.PaymentConfirmationReference);
        return Operation<ReservationView>("checkout.late_receipt", command.IdempotencyKey, reference, command, async () =>
        {
            await Lock($"capture:{reference}", ct);
            await Lock($"payment:{paymentRef}", ct);
            var (facility, reservation) = await LockReservation(await Reservation(command.ReservationId, command.CustomerId, ct), ct);
            if (reservation.SourceReferenceId != reference || reservation.Status != ReservationStatus.PendingResolution ||
                reservation.CaptureReference != reference || reservation.PaymentConfirmationReference != paymentRef || reservation.ImmediatePaymentRial <= 0)
                throw Error("payment_reference_mismatch");
            if (await payments.VerifyAsync(command, reservation.ImmediatePaymentRial, ct) != CreditPaymentOutcome.Confirmed)
                throw Error("payment_confirmation_required");
            await ReleaseReservation(facility, reservation, true, command.IdempotencyKey, Now, ct);
            return View(reservation);
        }, ct);
    }
    public Task<DrawView> ReverseDrawAsync(RestoreCredit command, CancellationToken ct = default) => Restore(command, true, ct);

    private Task<DrawView> Restore(RestoreCredit command, bool reversal, CancellationToken ct)
    {
        MutationAllowed(trusted: true);
        if (command.PrincipalRial <= 0) throw Invalid();
        var reference = Token(command.RestorationReference);
        return Operation<DrawView>("lending.principal", command.IdempotencyKey, reference, new { command, reversal }, async () =>
        {
            var snapshot = await db.Draws.AsNoTracking().SingleOrDefaultAsync(x => x.Id == command.DrawId && x.CustomerId == command.CustomerId, ct)
                ?? throw Missing();
            var facility = await Facility(snapshot.FacilityId, command.CustomerId, ct);
            await LockScopes(facility, ct);
            await Lock($"draw:{snapshot.Id:N}", ct);
            var draw = await db.Draws.SingleAsync(x => x.Id == snapshot.Id, ct);
            await db.Entry(draw).ReloadAsync(ct);
            var f = await MutableFacility(facility.Id, ct);
            if (command.PrincipalRial > draw.RemainingPrincipalRial || command.PrincipalRial > f.UtilizedAmountRial)
                throw Error("principal_exceeds_remaining");
            if (!await restorations.VerifyAsync(command, reversal, ct)) throw Error("restoration_not_verified", 403);
            draw.RemainingPrincipalRial = checked(draw.RemainingPrincipalRial - command.PrincipalRial);
            if (reversal) draw.ReversedPrincipalRial = checked(draw.ReversedPrincipalRial + command.PrincipalRial);
            draw.ConcurrencyVersion = checked(draw.ConcurrencyVersion + 1);
            await Move(f, f.Position with { Utilized = checked(f.UtilizedAmountRial - command.PrincipalRial),
                Consumed = reversal && !f.IsRevolving ? checked(f.ConsumedAmountRial - command.PrincipalRial) : f.ConsumedAmountRial },
                reversal ? "DrawReversed" : "PrincipalRestored", command.PrincipalRial, "Lending", reference,
                command.IdempotencyKey, reversal ? "draw_reversal" : "principal_repayment", null, Now, ct);
            return View(draw);
        }, ct);
    }
}
