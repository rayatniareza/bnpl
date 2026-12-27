using Npgsql;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Organizations.Contracts;
using RY.Products.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    private Task<FacilityView> Corporate(Guid customer, Guid organization, Guid program, Guid contract)
    {
        if (!facts.Customers.Values.Contains(customer)) facts.Customers[Guid.NewGuid()] = customer;
        var version = Guid.NewGuid();
        var membership = Guid.NewGuid();
        var start = clock.GetUtcNow().AddDays(-1);
        facts.Ceilings[organization] = 900 * Million;
        facts.Employees[membership] = (customer, new EligibleProgramConfiguration(organization, membership, program,
            contract, "TEST", "Synthetic program", 500 * Million, 500 * Million, 500 * Million, 500 * Million,
            DateOnly.FromDateTime(start.UtcDateTime), null, null));
        facts.Products[version] = new ProductTerms(Guid.NewGuid(), version, "CORP", "Synthetic", "PayLater",
            "Corporate", "Active", "Active", start, null, 1, long.MaxValue, 1, long.MaxValue, 1, 0, "Monthly",
            "NextBillingDate", 0, 30, true, false, false, true, true, true, Guid.NewGuid(), new());
        return InScope<ICreditActivation, FacilityView>(service => service.ActivateAsync(new(Guid.NewGuid(), customer,
            version, 500 * Million, true, start.AddDays(31), Guid.NewGuid(), organization, membership, program, contract), default));
    }

    [Fact]
    public async Task I_shared_program_accepts_exactly_one_of_two_competing_employee_requests()
    {
        var org = Guid.NewGuid();
        var program = Guid.NewGuid();
        var agreement = Guid.NewGuid();
        var first = await Corporate(Guid.NewGuid(), org, program, agreement);
        var second = await Corporate(Guid.NewGuid(), org, program, agreement);
        await Reserve(first, 450 * Million);
        var result = await Race(2, i => TryCredit(() => Reserve(i == 0 ? first : second, 40 * Million)));
        Assert.Single(result, r => r is not null);
        Assert.Equal(490 * Million, await Scalar<decimal>("SELECT sum(reserved_amount_rial + utilized_amount_rial) FROM credit.facilities"));
        Assert.Equal(2L, await Scalar<long>("SELECT count(*) FROM credit.reservations"));
        await History(first, result[0] is null ? 2 : 3);
        await History(second, result[1] is null ? 1 : 2);

        var snapshot = await InScope<ICreditReconciliationQuery, CreditReconciliationSnapshot>(query => query.SnapshotAsync());
        Assert.True(snapshot.Integrity.Valid);
        Assert.Equal(2, snapshot.Integrity.FacilitiesChecked);
        Assert.Equal(4L, snapshot.MovementCount);
        Assert.Collection(snapshot.OrganizationExposures,
            row => Assert.Equal(new OrganizationCreditExposure("Organization", org, null, 2, "1000000000", "0", "490000000", "0"), row),
            row => Assert.Equal(new OrganizationCreditExposure("OrganizationProgram", org, program, 2, "1000000000", "0", "490000000", "0"), row));
    }

    [Fact]
    public async Task J_corporate_suspension_leaves_personal_capacity_intact()
    {
        var personal = await OpenFacility();
        var org = Guid.NewGuid();
        var employee = await Corporate(personal.CustomerId, org, Guid.NewGuid(), Guid.NewGuid());
        await Reserve(employee, 30 * Million);
        facts.Suspended[org] = 1;
        Assert.Null(await TryCredit(() => Reserve(employee, Million)));
        await Reserve(personal, 10 * Million);
        await Position(personal, 200 * Million, 0, 10 * Million, 0, 190 * Million, 190 * Million);
        await Position(employee, 500 * Million, 0, 30 * Million, 0, 470 * Million, 0);
        Assert.Equal(1L, await Scalar<long>("SELECT count(DISTINCT customer_id) FROM credit.facilities"));
        await History(employee, 2);
        await History(personal, 2);
    }

    [Fact]
    public async Task Freeze_serializes_with_reservation()
    {
        var facility = await OpenFacility();
        var outcomes = await Race(2, async i => i == 0 ? (await ChangeFacility(facility, "freeze")).Status == "Frozen"
            : await TryCredit(() => Reserve(facility, 60 * Million)) is not null);
        Assert.True(outcomes[0]);
        var held = outcomes[1] ? 60 * Million : 0;
        await Position(facility, 200 * Million, 0, held, 0, 200 * Million - held, 0, "Frozen");
        await History(facility, outcomes[1] ? 3 : 2);
    }

    [Fact]
    public async Task Limit_decrease_and_reservation_cannot_both_consume_the_same_capacity()
    {
        var facility = await OpenFacility();
        var adjustment = await InScope<ICapacityOperations, AdjustmentView>(service => service.RequestAdjustment(
            facility.Id, "DecreaseLimit", Rial(150 * Million), "Synthetic decrease", Guid.NewGuid().ToString("N"), Guid.NewGuid(), default));
        var outcomes = await Race(2, async i => i == 0
            ? await TryCredit(() => InScope<ICapacityOperations, AdjustmentView>(service => service.ApproveAdjustment(
                adjustment.Id, Guid.NewGuid().ToString("N"), Guid.NewGuid(), default))) is not null
            : await TryCredit(() => Reserve(facility, 60 * Million)) is not null);
        Assert.NotEqual(outcomes[0], outcomes[1]);
        var limit = (outcomes[0] ? 50 : 200) * Million;
        var held = outcomes[1] ? 60 * Million : 0;
        await Position(facility, limit, 0, held, 0, limit - held, limit - held);
        await History(facility, 2);
    }

    [Fact]
    public async Task A_locked_customer_does_not_block_an_unrelated_credit_operation()
    {
        var first = await OpenFacility();
        var second = await OpenFacility();
        await using var blocker = new NpgsqlConnection(connection);
        await blocker.OpenAsync();
        await using var tx = await blocker.BeginTransactionAsync();
        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key,0))", blocker, tx);
        cmd.Parameters.AddWithValue("key", $"ry.credit.v1:customer:{first.CustomerId:N}");
        await cmd.ExecuteNonQueryAsync();
        var waiting = Reserve(first, Million);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!await Scalar<bool>("SELECT EXISTS(SELECT FROM pg_locks WHERE locktype='advisory' AND NOT granted AND database=(SELECT oid FROM pg_database WHERE datname=current_database()))"))
                await Task.Delay(50, timeout.Token);
            await Reserve(second, Million).WaitAsync(timeout.Token);
            Assert.False(waiting.IsCompleted);
        }
        finally { await tx.RollbackAsync(); }
        await waiting;
        await History(first, 2);
        await History(second, 2);
    }
}
