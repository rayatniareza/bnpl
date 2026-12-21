using RY.Credit.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    [Fact]
    public async Task Fifty_identical_reservations_commit_once()
    {
        var facility = await OpenFacility();
        var command = ReservationCommand(facility, 60 * Million);
        var results = await Race(50, _ => Reserve(command));
        var first = results[0];
        Assert.All(results, result => Assert.Equal(first.Id, result.Id));
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM credit.reservations"));
        await Position(facility, 200 * Million, 0, 60 * Million, 0, 140 * Million, 140 * Million);
        await History(facility, 2);
    }

    [Fact]
    public async Task Twenty_independent_reservations_cannot_overrun_one_facility()
    {
        var facility = await OpenFacility(50 * Million);
        var results = await Race(20, _ => TryCredit(() => Reserve(facility, 10 * Million)));
        Assert.Equal(5, results.Count(result => result is not null));
        Assert.Equal(5L, await Scalar<long>("SELECT count(*) FROM credit.reservations WHERE status = 1"));
        await Position(facility, 50 * Million, 0, 50 * Million, 0, 0, 0);
        await History(facility, 6);
    }

    [Theory]
    [InlineData("capture", "release", false)]
    [InlineData("expire", "release", true)]
    [InlineData("expire", "capture", true)]
    public async Task Competing_terminal_operations_apply_capacity_once(string operationA, string operationB, bool due)
    {
        var facility = await OpenFacility();
        var reservation = await Reserve(facility, 60 * Million);
        if (due) AdvanceUntilDue(reservation);
        await Race(2, async index =>
        {
            var operation = index == 0 ? operationA : operationB;
            if (operation == "expire") return await Expire();
            var result = await TryCredit(() => operation == "capture" ? Capture(reservation) : Release(reservation));
            return result is null ? 0 : 1;
        });

        var actual = Assert.IsType<ReservationView>(await ReadReservation(reservation));
        Assert.Contains(actual.Status, due ? new[] { "Released", "Expired" } : new[] { "Captured", "Released" });
        var captured = actual.Status == "Captured";
        Assert.Equal(captured, actual.DrawId.HasValue);
        Assert.Equal(captured ? 1L : 0L, await Scalar<long>("SELECT count(*) FROM credit.draws"));
        var used = captured ? 60 * Million : 0;
        await Position(facility, 200 * Million, used, 0, 0, 200 * Million - used, 200 * Million - used, consumed: 0);
        await History(facility, 3);
    }

    [Fact]
    public async Task Repeated_principal_restoration_commits_once()
    {
        var facility = await OpenFacility();
        var capture = await Capture(await Reserve(facility, 60 * Million));
        var command = new RestoreCredit(capture.DrawId!.Value, facility.CustomerId, 20 * Million,
            Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"));
        var results = await Race(20, _ => Restore(command));
        Assert.All(results, result => Assert.Equal(Rial(40 * Million), result.RemainingPrincipalRial));
        Assert.Equal(40 * Million, await Scalar<long>("SELECT remaining_principal_rial FROM credit.draws WHERE id=@p0", command.DrawId));
        await Position(facility, 200 * Million, 40 * Million, 0, 0, 160 * Million, 160 * Million, consumed: 0);
        await History(facility, 4);
    }

    private void AdvanceUntilDue(ReservationView reservation) =>
        clock.Advance(reservation.ExpiresAtUtc - clock.GetUtcNow() + TimeSpan.FromSeconds(1));

    private static async Task<T?> TryCredit<T>(Func<Task<T>> action) where T : class
    {
        try { return await action(); }
        catch (CreditOperationException exception) when (exception.Status is 409 or 422 or 410) { return null; }
    }
}
