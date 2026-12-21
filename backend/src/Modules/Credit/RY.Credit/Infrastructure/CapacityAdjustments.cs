using System.Collections.Immutable;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Domain;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine
{
    private static long Amount(string? value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0
        ? amount : throw Invalid();

    private static string OperatorReason(string? value) => value?.Trim() is { Length: > 0 and <= 128 } reason && !reason.Any(char.IsControl)
        ? reason : throw Invalid();

    private static AdjustmentView View(CreditAdjustment x) => new(x.Id, x.FacilityId, x.Action.ToString(), Rial(x.AmountRial), x.Reason,
        x.Status.ToString(), x.RequestedBy, x.ApprovedBy, x.CreatedAtUtc, x.ApprovedAtUtc);

    public async Task<CapacityPage<AdjustmentView>> Adjustments(Guid? facility, int page, int size, CancellationToken ct)
    {
        var rows = db.Adjustments.AsNoTracking().Where(x => facility == null || x.FacilityId == facility);
        var total = await rows.CountAsync(ct);
        var found = await Slice(rows.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id), page, size).ToArrayAsync(ct);
        return new(found.Select(View).ToImmutableArray(), total, page, size);
    }

    public Task<AdjustmentView> RequestAdjustment(Guid facility, string? action, string? amount, string? reason, string? key, Guid actor, CancellationToken ct)
    {
        MutationAllowed();
        var type = ParseStatus<AdjustmentAction>(action ?? "");
        var value = Amount(amount);
        var why = OperatorReason(reason);
        var retry = Token(key);
        return Operation<AdjustmentView>($"operator.request:{actor:N}", retry, null, new { facility, type, value, why }, async () =>
        {
            var f = await Facility(facility, null, ct);
            await LockScopes(f, ct);
            f = await MutableFacility(f.Id, ct);
            _ = Adjusted(f, type, value);
            var request = new CreditAdjustment { Id = Guid.NewGuid(), FacilityId = facility, Action = type, AmountRial = value,
                Reason = why, RequestedBy = actor, Status = AdjustmentStatus.Pending, CreatedAtUtc = Now };
            db.Adjustments.Add(request);
            await audit.WriteAsync("Credit", "CreditAdjustmentRequested", "CreditAdjustment", request.Id, reasonCode: type.ToString(), actorId: actor);
            return View(request);
        }, ct);
    }

    public Task<AdjustmentView> ApproveAdjustment(Guid id, string? key, Guid actor, CancellationToken ct)
    {
        MutationAllowed();
        var retry = Token(key);
        return Operation<AdjustmentView>($"operator.approve:{actor:N}", retry, null, id, async () =>
        {
            var snapshot = await db.Adjustments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
            if (snapshot.RequestedBy == actor) throw Error("adjustment_self_approval", 403);
            var f = await Facility(snapshot.FacilityId, null, ct);
            var rules = snapshot.Action == AdjustmentAction.IncreaseLimit ? await CurrentRules(f, true, ct) : null;
            await LockScopes(f, ct);
            f = await MutableFacility(f.Id, ct);
            var request = await db.Adjustments.SingleAsync(x => x.Id == id, ct);
            await db.Entry(request).ReloadAsync(ct);
            if (request.Status != AdjustmentStatus.Pending) throw Error("adjustment_not_pending");
            var next = Adjusted(f, request.Action, request.AmountRial);
            if (rules is not null) await CheckAllocation(f, next.Limit, rules, ct);
            var now = Now;
            request.Status = AdjustmentStatus.Approved;
            request.ApprovedBy = actor;
            request.ApprovedAtUtc = now;
            request.ConcurrencyVersion++;
            await Move(f, next, request.Action == AdjustmentAction.IncreaseLimit ? "LimitIncreased" : "LimitDecreased",
                request.AmountRial, "CreditOperations", id.ToString("N"), retry, request.Reason, actor, now, ct);
            await audit.WriteAsync("Credit", "CreditAdjustmentApproved", "CreditAdjustment", id, reasonCode: request.Action.ToString(), actorId: actor);
            return View(request);
        }, ct);
    }

    private Position Adjusted(CreditFacility f, AdjustmentAction action, long value)
    {
        if (f.Status is FacilityStatus.Closed or FacilityStatus.PendingActivation or FacilityStatus.Expired || f.ExpiresAtUtc <= Now)
            throw Error("facility_not_adjustable");
        if (action == AdjustmentAction.IncreaseLimit && value > long.MaxValue - f.CreditLimitRial) throw Error("limit_overflow");
        var next = f.Position with { Limit = action == AdjustmentAction.IncreaseLimit ? f.CreditLimitRial + value : f.CreditLimitRial - value };
        _ = next.Available(f.IsRevolving);
        return next;
    }

    public Task<FacilityView> Transition(Guid id, string action, string? amount, string? reason, string? key, Guid actor, CancellationToken ct)
    {
        MutationAllowed();
        var why = OperatorReason(reason);
        var retry = Token(key);
        var value = action is "block" or "unblock" ? Amount(amount) : amount is null ? 0 : throw Invalid();
        return Operation<FacilityView>($"operator.transition:{actor:N}", retry, null, new { id, action, value, why }, async () =>
        {
            var snapshot = await Facility(id, null, ct);
            var rules = action is "unfreeze" or "reactivate" ? await CurrentRules(snapshot, true, ct) : null;
            await LockScopes(snapshot, ct);
            var f = await MutableFacility(id, ct);
            var now = Now;
            var p = f.Position;
            var canActivate = f.ExpiresAtUtc is null || f.ExpiresAtUtc > now;
            var (next, type) = action switch
            {
                "freeze" when f.Status == FacilityStatus.Active && canActivate => (p with { Status = FacilityStatus.Frozen }, "FacilityFrozen"),
                "unfreeze" when f.Status == FacilityStatus.Frozen && canActivate => (p with { Status = FacilityStatus.Active }, "FacilityUnfrozen"),
                "suspend" when f.Status is FacilityStatus.Active or FacilityStatus.Frozen && canActivate => (p with { Status = FacilityStatus.Suspended }, "FacilitySuspended"),
                "reactivate" when f.Status == FacilityStatus.Suspended && canActivate => (p with { Status = FacilityStatus.Active }, "FacilityReactivated"),
                "expire" when f.Status is FacilityStatus.Active or FacilityStatus.Frozen or FacilityStatus.Suspended => (p with { Status = FacilityStatus.Expired }, "FacilityExpired"),
                "close" when (f.Status is FacilityStatus.Active or FacilityStatus.Frozen or FacilityStatus.Suspended or FacilityStatus.Expired) &&
                    p.Utilized == 0 && p.Reserved == 0 && p.Blocked == 0 && !await db.Reservations.AnyAsync(r => r.FacilityId == id &&
                        (r.Status == ReservationStatus.Active || r.Status == ReservationStatus.PendingResolution), ct) => (p with { Status = FacilityStatus.Closed }, "FacilityClosed"),
                "block" when f.Status is FacilityStatus.Active or FacilityStatus.Frozen or FacilityStatus.Suspended && value <= p.Available(f.IsRevolving) =>
                    (p with { Blocked = checked(p.Blocked + value) }, "AmountBlocked"),
                "unblock" when f.Status is not (FacilityStatus.Closed or FacilityStatus.PendingActivation) && value <= p.Blocked =>
                    (p with { Blocked = p.Blocked - value }, "AmountUnblocked"),
                _ => throw Error("facility_transition_invalid")
            };
            if (rules is not null) await CheckAllocation(f, next.Limit, rules, ct);
            await Move(f, next, type, value, "CreditOperations", id.ToString("N"), retry, why, actor, now, ct);
            return View(f, rules is not null ? await Headroom(f, rules, ct) : await Spendable(f, ct));
        }, ct);
    }
}
