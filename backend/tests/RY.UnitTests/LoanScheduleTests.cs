using System.Globalization;
using RY.Lending.Application;
using RY.Lending.Domain;
using RY.Products.Contracts;
using RY.Products.Domain;

namespace RY.UnitTests;

public sealed class LoanScheduleTests
{
    private static readonly ProductTerms Four = new(Guid.NewGuid(), Guid.NewGuid(), "development", "Test", "PayInFour",
        "Individual", "Active", "Active", DateTimeOffset.UnixEpoch, null, 1, long.MaxValue, 1, long.MaxValue, 4, 2500,
        "Monthly", "AtPurchase", 0, 30, true, true, false, true, false, true, Guid.NewGuid(), new());

    [Theory]
    [InlineData(1402, 29)]
    [InlineData(1403, 30)]
    public void Esfand_clamps_but_does_not_change_subsequent_billing_day(int year, int esfand)
    {
        var calendar = new PersianCalendar();
        var start = new DateOnly(year, 11, 30, calendar);
        var parts = new Schedule(new PurchaseBreakdown()).Calculate(Four, 120_000_000, start);
        Assert.Equal(4, parts.Length);
        Assert.True(parts[0].Checkout);
        Assert.Equal(start, parts[0].DueDate);
        Assert.Equal(new DateOnly(year, 12, esfand, calendar), parts[1].DueDate);
        Assert.Equal(new DateOnly(year + 1, 1, 30, calendar), parts[2].DueDate);
        Assert.All(parts, p => Assert.Equal(30_000_000, p.AmountRial));
        Assert.Equal(90_000_000, parts.Where(p => !p.Checkout).Sum(p => p.AmountRial));
    }

    [Fact]
    public void Odd_rials_are_preserved_and_zero_installments_rejected()
    {
        var scheduler = new Schedule(new PurchaseBreakdown());
        var start = new DateOnly(2026, 12, 21);
        Assert.Equal(new long[] { 25, 26, 26, 25 }, scheduler.Calculate(Four, 102, start).Select(p => p.AmountRial));
        Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.Calculate(Four, 2, start));
        var later = Four with { ProductType = "PayLater", FirstPaymentTiming = "NextBillingDate", InitialPaymentBasisPoints = 0, InstallmentCount = 1 };
        Assert.False(Assert.Single(scheduler.Calculate(later, 101, start)).Checkout);
    }

    [Fact]
    public void Repayment_and_refund_preserve_original_amounts_and_allocate_from_opposite_ends()
    {
        var loan = new Loan { Snapshot = "test", Financed = 90, Initial = 30, Gross = 120 };
        for (var n = 2; n <= 4; n++) loan.Parts.Add(new Installment { Number = n, Original = 30 });
        var now = DateTimeOffset.UnixEpoch;
        loan.Allocate(Guid.NewGuid(), 20, false, now);
        loan.Allocate(Guid.NewGuid(), 40, true, now);
        Assert.Equal(30, loan.Outstanding);
        Assert.Equal(new long[] { 10, 20, 0 }, loan.Parts.Select(p => p.Remaining));
        Assert.All(loan.Parts, p => Assert.Equal(30, p.Original));
    }
}
