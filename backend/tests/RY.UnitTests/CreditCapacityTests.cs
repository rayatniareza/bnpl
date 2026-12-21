using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Credit.Infrastructure;

namespace RY.UnitTests;

public sealed class CreditCapacityTests
{
    [Theory]
    [InlineData(true, 0, 70)]
    [InlineData(false, 60, 40)]
    public void Repayment_has_different_draw_capacity_for_revolving_facilities(bool revolving, long consumed, long expected)
    {
        var position = new Position(100, 30, 0, 0, consumed, FacilityStatus.Frozen);
        Assert.Equal(expected, position.Available(revolving));
    }

    [Fact]
    public void Obligations_cannot_underflow_capacity_or_overflow_their_intermediate_sum()
    {
        var position = new Position(long.MaxValue, long.MaxValue, 1, 0, 0, FacilityStatus.Active);
        Assert.Equal("credit.inconsistent_capacity", Assert.Throws<CreditOperationException>(() => position.Available(true)).Code);
        Assert.Throws<CreditOperationException>(() => new Position(100, 60, 0, 0, 59, FacilityStatus.Active).Available(false));
    }

    [Fact]
    public async Task Default_adapters_fail_closed_even_when_no_immediate_payment_is_required()
    {
        var evidence = new UnavailableCreditEvidence();
        Assert.Null(await evidence.VerifyAsync(new(Guid.NewGuid(), Guid.NewGuid(), "capture", null, "retry"), 0, default));
        Assert.False(await evidence.VerifyAsync(new(Guid.NewGuid(), Guid.NewGuid(), 100, "principal", "retry"), false, default));
    }
}
