using System.Globalization;
using RY.Credit.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    private const long Million = 1_000_000;

    [Theory]
    [InlineData("A", 200, 0, 0, 0, 200, "Active")]
    [InlineData("B", 200, 0, 60, 0, 140, "Active")]
    [InlineData("C", 200, 60, 0, 0, 140, "Active")]
    [InlineData("D", 200, 40, 0, 0, 160, "Active")]
    [InlineData("E", 200, 40, 0, 30, 130, "Active")]
    [InlineData("F", 200, 40, 0, 30, 130, "Frozen")]
    public async Task Individual_credit_scenarios_A_to_F(string scenario, long limit, long utilized, long reserved,
        long blocked, long available, string status)
    {
        var facility = await OpenFacility();
        if (scenario[0] >= 'B')
        {
            var reservation = await Reserve(facility, 60 * Million);
            if (scenario[0] >= 'C')
            {
                var capture = await Capture(reservation);
                if (scenario[0] >= 'D') await Restore(capture, 20 * Million);
            }
        }
        if (scenario[0] >= 'E') await ChangeFacility(facility, "block", 30 * Million);
        if (scenario == "F") await ChangeFacility(facility, "freeze");

        await Position(facility, limit * Million, utilized * Million, reserved * Million, blocked * Million,
            available * Million, scenario == "F" ? 0 : available * Million, status);
        await History(facility, scenario[0] - 'A' + 1);
    }

    [Fact]
    public async Task G_non_revolving_restoration_reduces_debt_but_not_original_draw_consumption()
    {
        var facility = await OpenFacility(100 * Million, revolving: false);
        var capture = await Capture(await Reserve(facility, 60 * Million));
        var draw = await Restore(capture, 30 * Million);
        Assert.Equal(Rial(30 * Million), draw.RemainingPrincipalRial);
        await Position(facility, 100 * Million, 30 * Million, 0, 0, 40 * Million, 40 * Million, consumed: 60 * Million);
        await History(facility, 4);
    }

    [Fact]
    public async Task H_insufficient_credit_creates_no_reservation_or_movement()
    {
        var facility = await OpenFacility(50 * Million);
        var before = await CapacitySnapshot();
        await Assert.ThrowsAsync<CreditOperationException>(() => Reserve(facility, 60 * Million));
        Assert.Equal(before, await CapacitySnapshot());
        await Position(facility, 50 * Million, 0, 0, 0, 50 * Million, 50 * Million);
        await History(facility, 1);
    }

    [Fact]
    public async Task K_approval_reserve_release_freeze_and_reactivation_do_not_post_to_ledger()
    {
        var facility = await OpenFacility();
        Assert.Equal(ledgerBefore, await LedgerSnapshot());
        var reservation = await Reserve(facility, 60 * Million);
        Assert.Equal(ledgerBefore, await LedgerSnapshot());
        await Release(reservation);
        Assert.Equal(ledgerBefore, await LedgerSnapshot());
        await ChangeFacility(facility, "freeze");
        Assert.Equal(ledgerBefore, await LedgerSnapshot());
        await ChangeFacility(facility, "unfreeze");
        await Position(facility, 200 * Million, 0, 0, 0, 200 * Million, 200 * Million);
        await History(facility, 5);
    }

    private static string Rial(long amount) => amount.ToString(CultureInfo.InvariantCulture);

    private ReserveCredit ReservationCommand(FacilityView facility, long amount, Guid? merchant = null,
        string? reference = null, string? key = null) => new(facility.Id, facility.CustomerId,
        merchant ?? TestMerchant, null, amount, reference ?? Guid.NewGuid().ToString("N"), key ?? Guid.NewGuid().ToString("N"));

    private Task<ReservationView> Reserve(FacilityView facility, long amount) => Reserve(ReservationCommand(facility, amount));
    private Task<ReservationView> Reserve(ReserveCredit command) => InScope<ICreditReservationService, ReservationView>(
        service => service.ReserveAsync(command));
    private Task<ReservationView> Release(ReservationView reservation) => InScope<ICreditReservationService, ReservationView>(
        service => service.ReleaseAsync(new(reservation.Id, reservation.CustomerId, Guid.NewGuid().ToString("N"))));
    private Task<ReservationView> Capture(ReservationView reservation) => InScope<ICreditCaptureService, ReservationView>(service =>
        service.CaptureAsync(new(reservation.Id, reservation.CustomerId, Guid.NewGuid().ToString("N"), null, Guid.NewGuid().ToString("N"))));
    private Task<DrawView> Restore(ReservationView captured, long amount) => Restore(new(captured.DrawId!.Value,
        captured.CustomerId, amount, Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N")));
    private Task<DrawView> Restore(RestoreCredit command) => InScope<ICreditRestorationService, DrawView>(service => service.RestoreAsync(command));
    private Task<int> Expire() => InScope<ICreditReservationService, int>(service => service.ExpireAsync(100));
    private Task<ReservationView?> ReadReservation(ReservationView reservation) => InScope<ICreditReservationService, ReservationView?>(
        service => service.GetReservationAsync(reservation.Id, reservation.CustomerId));
    private Task<FacilityView?> ReadFacility(FacilityView facility) => InScope<ICreditFacilityQuery, FacilityView?>(
        service => service.GetAsync(facility.Id, facility.CustomerId));

    private async Task Position(FacilityView facility, long limit, long utilized, long reserved, long blocked,
        long available, long spendable, string status = "Active", long? consumed = null)
    {
        var actual = Assert.IsType<FacilityView>(await ReadFacility(facility));
        Assert.Equal(facility.Id, actual.Id);
        Assert.Equal(facility.CustomerId, actual.CustomerId);
        Assert.Equal("IRR", actual.Currency);
        Assert.Equal(new CreditPosition(Rial(limit), Rial(utilized), Rial(reserved), Rial(blocked),
            Rial(consumed ?? 0), status), CurrentPosition(actual));
        Assert.Equal(Rial(available), actual.RawAvailableRial);
        Assert.Equal(Rial(spendable), actual.SpendableRial);
        output.WriteLine($"Credit position (IRR): limit={limit}; utilized={utilized}; reserved={reserved}; blocked={blocked}; consumed={actual.ConsumedAmountRial}; raw={available}; spendable={spendable}; status={status}");
    }

    private static CreditPosition CurrentPosition(FacilityView facility) => new(facility.CreditLimitRial,
        facility.UtilizedAmountRial, facility.ReservedAmountRial, facility.BlockedAmountRial,
        facility.ConsumedAmountRial, facility.Status);
}
