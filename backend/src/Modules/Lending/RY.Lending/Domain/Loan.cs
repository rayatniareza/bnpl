using RY.Lending.Contracts;

namespace RY.Lending.Domain;

internal sealed class Loan
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public long Sequence { get; private set; }
    public Guid OrderId { get; init; }
    public Guid CustomerId { get; init; }
    public Guid MerchantId { get; init; }
    public Guid FacilityId { get; init; }
    public Guid DrawId { get; init; }
    public Guid? OrganizationId { get; init; }
    public Guid ProductVersionId { get; init; }
    public required string Snapshot { get; init; }
    public long Gross { get; init; }
    public long Initial { get; init; }
    public long Financed { get; init; }
    public long Repaid { get; private set; }
    public long Refunded { get; private set; }
    public long Outstanding => checked(Financed - Repaid - Refunded);
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? ClosedAtUtc { get; private set; }
    public DateOnly Maturity { get; init; }
    public List<Installment> Parts { get; } = [];

    public string Status(DateOnly date) => Outstanding == 0 ? Refunded > 0 ? "Refunded" : "Settled" :
        Parts.Any(x => x.Remaining > 0 && x.Due < date) ? "Overdue" : "Active";

    public Allocation[] Allocate(Guid operation, long amount, bool refund, DateTimeOffset now)
    {
        if (amount <= 0 || amount > Outstanding || ClosedAtUtc.HasValue) throw new LendingError("lending.invalid_allocation");
        var remaining = amount;
        var result = new List<Allocation>();
        var eligible = Parts.Where(p => !p.Checkout && p.Remaining > 0);
        foreach (var part in refund ? eligible.OrderByDescending(x => x.Number) : eligible.OrderBy(x => x.Number))
        {
            var applied = Math.Min(remaining, part.Remaining);
            part.Apply(applied, refund, now);
            result.Add(new(operation, part.Id, applied, refund, now));
            remaining -= applied;
            if (remaining == 0) break;
        }
        if (remaining != 0) throw new LendingError("lending.projection_mismatch");
        if (refund) Refunded = checked(Refunded + amount);
        else Repaid = checked(Repaid + amount);
        if (Outstanding == 0) ClosedAtUtc = now;
        return result.ToArray();
    }
}

internal sealed class Installment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LoanId { get; init; }
    public int Number { get; init; }
    public DateOnly Due { get; init; }
    public long Original { get; init; }
    public bool Checkout { get; init; }
    public long Paid { get; private set; }
    public long Reduction { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }
    public long Remaining => checked(Original - Paid - Reduction);
    public string Status(DateOnly date) => Remaining == 0 ? Paid == 0 ? "Cancelled" : "Paid" :
        date > Due ? "Overdue" : Paid > 0 ? "PartiallyPaid" : date == Due ? "Due" : "Scheduled";

    public void Apply(long amount, bool refund, DateTimeOffset now)
    {
        if (amount <= 0 || amount > Remaining) throw new LendingError("lending.over_allocated");
        if (refund) Reduction = checked(Reduction + amount);
        else Paid = checked(Paid + amount);
        if (!refund && Remaining == 0) PaidAtUtc = now;
    }
}

internal sealed record Allocation(Guid OperationId, Guid InstallmentId, long Amount, bool Refund, DateTimeOffset AppliedAtUtc);
