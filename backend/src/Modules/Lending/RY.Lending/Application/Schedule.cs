using System.Globalization;
using RY.Lending.Contracts;
using RY.Products.Contracts;

namespace RY.Lending.Application;

internal sealed class Schedule(IPurchaseBreakdown price) : IInstallmentSchedule
{
    public ScheduledPart[] Calculate(ProductTerms terms, long grossRial, DateOnly date)
    {
        var (initial, _, future) = price.Calculate(terms, grossRial);
        var schedule = new List<ScheduledPart>();
        if (initial > 0) schedule.Add(new(1, date, initial, true));
        var calendar = new PersianCalendar();
        var anchor = date.ToDateTime(TimeOnly.MinValue);
        for (var index = 0; index < future.Length; index++)
        {
            // Always start at the purchase day. AddMonths clamps Esfand without carrying the clamp forward.
            var due = terms.RepaymentFrequency switch
            {
                "Weekly" => date.AddDays(checked(7 * (index + 1))),
                "Monthly" => DateOnly.FromDateTime(calendar.AddMonths(anchor, index + 1)),
                _ => throw new LendingError("lending.frequency")
            };
            schedule.Add(new(schedule.Count + 1, due.AddDays(terms.GracePeriodDays), future[index], false));
        }
        if (schedule.Count != terms.InstallmentCount || schedule.Sum(x => x.AmountRial) != grossRial || schedule.Any(x => x.AmountRial <= 0))
            throw new LendingError("lending.invalid_schedule");
        return schedule.ToArray();
    }
}
