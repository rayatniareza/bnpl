using System.Collections.Immutable;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Domain;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine
{
    public async Task<FacilityView?> GetAsync(Guid facilityId, Guid customerId, CancellationToken ct = default)
    {
        var f = await db.Facilities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == facilityId && x.CustomerId == customerId, ct);
        return f is null ? null : View(f, await Spendable(f, ct));
    }

    public async Task<string> GetSpendableAsync(Guid facilityId, Guid customerId, CancellationToken ct = default) =>
        (await GetAsync(facilityId, customerId, ct))?.SpendableRial ?? throw Missing();

    public async Task<ImmutableArray<FacilityView>> ListAsync(Guid customerId, CancellationToken ct = default) =>
        await FacilityViews(await db.Facilities.AsNoTracking().Where(x => x.CustomerId == customerId)
            .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct), ct);

    private async Task<ImmutableArray<FacilityView>> FacilityViews(CreditFacility[] rows, CancellationToken ct)
    {
        var result = ImmutableArray.CreateBuilder<FacilityView>(rows.Length);
        foreach (var f in rows) result.Add(View(f, await Spendable(f, ct)));
        return result.MoveToImmutable();
    }

    public async Task<FacilityView> FacilityDetails(Guid id, Guid? customer, CancellationToken ct)
    {
        var f = await Facility(id, customer, ct);
        return View(f, await Spendable(f, ct));
    }

    public async Task<CapacityPage<FacilityView>> Facilities(Guid? customer, string? status, int page, int size, CancellationToken ct)
    {
        var rows = db.Facilities.AsNoTracking().Where(x => customer == null || x.CustomerId == customer);
        if (status is not null)
        {
            var value = ParseStatus<FacilityStatus>(status);
            rows = rows.Where(x => x.Status == value);
        }
        var total = await rows.CountAsync(ct);
        var found = await Slice(rows.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id), page, size).ToArrayAsync(ct);
        return new(await FacilityViews(found, ct), total, page, size);
    }

    private static T ParseStatus<T>(string status) where T : struct, Enum =>
        Enum.TryParse<T>(status, false, out var value) && value.ToString() == status ? value : throw Invalid();

    private static IQueryable<T> Slice<T>(IQueryable<T> rows, int page, int size)
    {
        if (page is < 1 or > 10000 || size is < 1 or > 100) throw Invalid();
        return rows.Skip((page - 1) * size).Take(size);
    }

    public async Task<CapacityPage<ReservationView>> Reservations(Guid? facility, Guid? customer, string? status, int page, int size, CancellationToken ct)
    {
        var rows = db.Reservations.AsNoTracking().Where(x => (facility == null || x.FacilityId == facility) && (customer == null || x.CustomerId == customer));
        if (status is not null)
        {
            var value = ParseStatus<ReservationStatus>(status);
            rows = rows.Where(x => x.Status == value);
        }
        var total = await rows.CountAsync(ct);
        var found = await Slice(rows.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id), page, size).ToArrayAsync(ct);
        return new(found.Select(View).ToImmutableArray(), total, page, size);
    }

    public async Task<ReservationView> ReservationDetails(Guid id, CancellationToken ct) =>
        View(await db.Reservations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing());

    private static CreditPosition View(Position p) => new(Rial(p.Limit), Rial(p.Utilized), Rial(p.Reserved), Rial(p.Blocked), Rial(p.Consumed), p.Status.ToString());

    public async Task<CapacityPage<MovementView>> Movements(Guid? facility, Guid? customer, int page, int size, CancellationToken ct)
    {
        var rows = db.Movements.AsNoTracking().Where(m => (facility == null || m.FacilityId == facility) &&
            (customer == null || db.Facilities.Any(f => f.Id == m.FacilityId && f.CustomerId == customer)));
        var total = await rows.CountAsync(ct);
        var found = await Slice(rows.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.FacilityId).ThenByDescending(x => x.SequenceNumber), page, size).ToArrayAsync(ct);
        return new(found.Select(m => new MovementView(m.Id, m.FacilityId, m.SequenceNumber, m.MovementType, Rial(m.AmountRial),
            View(m.Before), View(m.After), customer is null ? m.SourceModule : "Credit", customer is null ? m.SourceReferenceId : "",
            customer is null ? m.ActorId : null, customer is null ? m.ReasonCode : "", m.CreatedAtUtc,
            customer is null ? m.CorrelationId : null)).ToImmutableArray(), total, page, size);
    }

    private static string Exact(decimal amount) => amount.ToString("0", CultureInfo.InvariantCulture);

    public async Task<CapacitySummary> Summary(Guid customer, CancellationToken ct)
    {
        var facilities = await ListAsync(customer, ct);
        decimal Sum(Func<FacilityView, string> select) => facilities.Sum(x => decimal.Parse(select(x), CultureInfo.InvariantCulture));
        // Per-facility headrooms are alternative draws, not independent pools under shared ceilings.
        var spendable = Sum(x => x.SpendableRial);
        if (ConfiguredCeiling("CustomerExposure", customer) is { } ceiling)
            spendable = Math.Min(spendable, Math.Max(0, ceiling - Sum(x => x.UtilizedAmountRial) - Sum(x => x.ReservedAmountRial)));
        return new(Exact(Sum(x => x.CreditLimitRial)), Exact(Sum(x => x.UtilizedAmountRial)), Exact(Sum(x => x.ReservedAmountRial)),
            Exact(Sum(x => x.BlockedAmountRial)), Exact(Sum(x => x.RawAvailableRial)), Exact(spendable));
    }

    public async Task<ExposureView> GetExposureAsync(string scope, Guid scopeId, CancellationToken ct = default)
    {
        if (scopeId == Guid.Empty) throw Invalid();
        var rows = db.Facilities.AsNoTracking();
        rows = scope switch
        {
            "customer" => rows.Where(x => x.CustomerId == scopeId),
            "facility" => rows.Where(x => x.Id == scopeId),
            "organization" => rows.Where(x => x.OrganizationId == scopeId),
            "program" => rows.Where(x => x.OrganizationProgramId == scopeId),
            "agreement" => rows.Where(x => x.OrganizationContractId == scopeId),
            _ => throw Invalid()
        };
        var now = Now;
        var totals = await rows.GroupBy(_ => 1).Select(g => new
        {
            Limit = g.Sum(x => x.Status != FacilityStatus.Closed && x.Status != FacilityStatus.Expired &&
                (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now) ? (decimal)x.CreditLimitRial : 0),
            Utilized = g.Sum(x => (decimal)x.UtilizedAmountRial), Reserved = g.Sum(x => (decimal)x.ReservedAmountRial),
            Blocked = g.Sum(x => (decimal)x.BlockedAmountRial)
        }).SingleOrDefaultAsync(ct);
        var allocation = scope == "customer" ? ConfiguredCeiling("CustomerAllocation", scopeId) : null;
        long? ceiling = scope == "customer" ? ConfiguredCeiling("CustomerExposure", scopeId) : null;
        if (scope == "facility") ceiling = (await rows.Select(x => (long?)x.CreditLimitRial).SingleOrDefaultAsync(ct));
        var organization = scope == "organization" ? scopeId : scope is "program" or "agreement"
            ? await rows.Select(x => x.OrganizationId).FirstOrDefaultAsync(ct) : null;
        if (scope is "organization" or "agreement")
        {
            if (organization is { } id && await organizations.GetApplicableOrganizationContract(id, BusinessDate(now), ct) is { } agreement &&
                (scope == "organization" || agreement.ContractId == scopeId)) ceiling = agreement.AggregateExposureCeilingRial;
        }
        if (scope == "program" && organization is { } owner)
        {
            var members = await rows.Select(x => x.CustomerId).Distinct().ToArrayAsync(ct);
            foreach (var member in members)
            {
                var match = (await organizations.GetEligibleProgramConfigurations(owner, member, BusinessDate(now), ct)).FirstOrDefault(x => x.ProgramId == scopeId);
                if (match is not null) { ceiling = match.AggregateProgramCeilingRial; break; }
            }
        }
        return new(scope, scopeId, Exact(totals?.Limit ?? 0), Exact(totals?.Utilized ?? 0), Exact(totals?.Reserved ?? 0), Exact(totals?.Blocked ?? 0),
            allocation is { } allocated ? Rial(allocated) : null, ceiling is { } maximum ? Rial(maximum) : null);
    }
}
