using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RY.Credit.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    [Fact]
    public async Task Restart_recovers_and_expires_an_active_reservation()
    {
        var facility = await OpenFacility();
        var reservation = await Reserve(facility, 60 * Million);
        await RestartCreditHost();
        var restored = Assert.IsType<ReservationView>(await ReadReservation(reservation));
        Assert.Equal(reservation, restored);
        Assert.Equal(0, await Expire());
        await Position(facility, 200 * Million, 0, 60 * Million, 0, 140 * Million, 140 * Million);
        AdvanceUntilDue(reservation);
        Assert.Equal(1, await Expire());
        Assert.Equal(0, await Expire());
        Assert.Equal("Expired", (await ReadReservation(reservation))!.Status);
        await Position(facility, 200 * Million, 0, 0, 0, 200 * Million, 200 * Million);
        await History(facility, 3);
    }

    [Fact]
    public async Task Deferred_commit_failure_rolls_back_reservation_projection_history_and_idempotency()
    {
        var facility = await OpenFacility();
        var before = await CapacitySnapshot();
        await using var inject = sql.CreateCommand("""
            CREATE FUNCTION credit.fail_test_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'credit_test_commit_failure'; END; $$;
            CREATE CONSTRAINT TRIGGER fail_test_commit AFTER INSERT ON credit.reservations
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION credit.fail_test_commit();
            """);
        await inject.ExecuteNonQueryAsync();
        var command = ReservationCommand(facility, 60 * Million);
        var failure = await Record.ExceptionAsync(() => Reserve(command));
        Assert.NotNull(failure);
        Assert.True(IsInjectedFailure(failure));
        Assert.Equal(before, await CapacitySnapshot());
        await History(facility, 1);

        await using var clear = sql.CreateCommand("DROP TRIGGER fail_test_commit ON credit.reservations");
        await clear.ExecuteNonQueryAsync();
        await Reserve(command);
        await Position(facility, 200 * Million, 0, 60 * Million, 0, 140 * Million, 140 * Million);
        await History(facility, 2);
    }

    [Fact]
    public async Task Lost_acknowledgement_after_commit_replays_without_a_second_effect()
    {
        var facility = await OpenFacility();
        var command = ReservationCommand(facility, 60 * Million);
        await Assert.ThrowsAsync<IOException>(async () =>
        {
            await Reserve(command);
            throw new IOException("Synthetic acknowledgement loss after the service returns");
        });
        var committed = await CapacitySnapshot();
        var id = await Scalar<Guid>("SELECT id FROM credit.reservations WHERE source_reference_id=@p0", command.SourceReferenceId);
        await RestartCreditHost();
        Assert.Equal(id, (await Reserve(command)).Id);
        Assert.Equal(committed, await CapacitySnapshot());
        await Position(facility, 200 * Million, 0, 60 * Million, 0, 140 * Million, 140 * Million);
        await History(facility, 2);
    }

    private async Task RestartCreditHost()
    {
        await host.DisposeAsync();
        host = new CreditHost(connection!, clock, facts);
        sql = host.Services.GetRequiredService<NpgsqlDataSource>();
    }

    private static bool IsInjectedFailure(Exception exception) =>
        exception is PostgresException { MessageText: "credit_test_commit_failure" } ||
        exception.InnerException is { } inner && IsInjectedFailure(inner);
}
