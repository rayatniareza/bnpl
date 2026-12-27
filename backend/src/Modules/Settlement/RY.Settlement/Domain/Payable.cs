using RY.Settlement.Contracts;

namespace RY.Settlement.Domain;

internal sealed class Payable
{
    public Guid OrderId { get; init; }
    public Guid MerchantId { get; init; }
    public Guid BranchId { get; init; }
    public Guid JournalId { get; init; }
    public Guid AgreementId { get; init; }
    public required string Snapshot { get; init; }
    public long Gross { get; init; }
    public long Commission { get; init; }
    public long Net { get; init; }
    public long Adjusted { get; private set; }
    public long Paid { get; private set; }
    public long Remaining => Math.Max(0, Net - Adjusted - Paid);
    public long Receivable => Math.Max(0, Paid - (Net - Adjusted));
    public Guid? BatchId { get; private set; }
    public DateOnly? EligibleOn { get; init; }
    public long Threshold { get; init; }
    public bool Held { get; private set; }
    public Guid? HistoricalAccountId { get; init; }

    internal void Claim(Guid batchId)
    {
        if (Held || Remaining <= 0 || batchId == Guid.Empty) throw new SettlementError("settlement.already_claimed");
        Held = true;
        BatchId = batchId;
    }

    internal void Finish(Guid batchId, long paid)
    {
        if (!Held || BatchId != batchId || paid < 0 || paid > Remaining) throw new SettlementError("settlement.invalid_claim");
        Paid = checked(Paid + paid);
        Held = false;
        if (paid == 0) BatchId = null;
    }

    public (long PayableReduction, long MerchantReceivable) Reduce(long netReduction)
    {
        if (netReduction < 0 || netReduction > Net - Adjusted || Held)
            throw new SettlementError("settlement.refund_unavailable");
        var payable = Math.Min(Remaining, netReduction);
        Adjusted = checked(Adjusted + netReduction);
        return (payable, netReduction - payable);
    }

    public static DateOnly? Cutoff(DateOnly date, string frequency, int? delay, DayOfWeek? weekday, int? day, string calendar)
    {
        if (calendar != "CalendarDays") return null; // A business calendar must be supplied before eligibility.
        return frequency switch
        {
            "Daily" => date,
            "CustomDelay" when delay is >= 0 => date.AddDays(delay.Value),
            "Weekly" when weekday.HasValue => date.AddDays(((int)weekday - (int)date.DayOfWeek + 7) % 7),
            "Monthly" when day is >= 1 and <= 31 => Monthly(date, day.Value),
            _ => throw new SettlementError("settlement.invalid_policy")
        };
    }

    private static DateOnly Monthly(DateOnly date, int day)
    {
        var month = new DateOnly(date.Year, date.Month, 1);
        DateOnly Target() => month.AddDays(Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
        if (Target() < date) month = month.AddMonths(1);
        return Target();
    }
}
