using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RY.Ledger.Application;
using RY.Orders.Infrastructure;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private async Task<T> Check<T>(string query)
    {
        await using var connection = new NpgsqlConnection(scenarioConnection);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(query, connection);
        return Assert.IsType<T>(await cmd.ExecuteScalarAsync());
    }

    private async Task RunOrder(Guid id)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CheckoutProcessor>().Process(id, default);
    }

    private async Task<(Guid Order, string Token)> BeginCheckout(HttpClient admin, HttpClient customer, HttpClient seller)
    {
        await SuperAdmin(admin);
        var (merchant, branch, terminal) = await SalesFixture(admin, seller);
        await ApproveApplication(admin, await Submit(customer));
        var offer = (await customer.GetFromJsonAsync<JsonElement[]>($"{Me}/credit/products"))!
            .Single(p => p.GetProperty("code").GetString() == "RY-BNPL-4");
        var draft = await Write(customer, $"{Me}/credit/applications", new
        {
            productId = offer.GetProperty("productId"), productVersionId = offer.GetProperty("productVersionId"),
            applicationType = "Individual", requestedAmountRial = "200000000"
        });
        var id = draft.GetProperty("id").GetGuid();
        var pending = await Write(customer, $"{Me}/credit/applications/{id}/submit", new { version = draft.GetProperty("version"), acceptTerms = true });
        var path = Admin + "/credit/applications/" + id;
        var assigned = await Write(admin, path + "/assign", new { version = pending.GetProperty("version") });
        var approved = await Write(admin, path + "/approve", new { version = assigned.GetProperty("version"), approvedAmountRial = "200000000" });
        await Write(admin, path + "/activate", new { version = approved.GetProperty("version") });
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "order-1");
        var order = await Write(seller, $"{Portal}/orders?merchantId={merchant}", new
        {
            branchId = branch, terminalId = terminal, reference = "CYCLE01", description = "Synthetic purchase",
            amountRial = "120000000", validMinutes = 60
        });
        var token = order.GetProperty("checkoutToken").GetString()!;
        var checkout = Me + "/checkout";
        var preview = await Write(customer, checkout, new { token, action = "inspect" });
        var option = Assert.Single(preview.GetProperty("options").EnumerateArray());
        Assert.Equal("30000000", option.GetProperty("initialRial").GetString());
        var input = new { token, action = "accept", acceptTerms = true, facilityId = option.GetProperty("facilityId"), productVersionId = option.GetProperty("productVersionId") };
        await Write(customer, checkout, input);
        await Write(customer, checkout, input);
        var sale = order.GetProperty("id").GetGuid();
        await RunOrder(sale);
        Assert.Equal(90_000_000L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        return (sale, token);
    }

    private async Task OpenCyclePeriod()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<IManualLedger>();
        await ledger.CreatePeriodAsync(new("CYCLE", "Cycle period", BusinessDate, BusinessDate.AddDays(30)),
            new(Guid.NewGuid(), "Synthetic finance admin", true), default);
    }

    [Theory]
    [InlineData("failure", "Failed", 0L)]
    [InlineData("cancel", "Cancelled", 0L)]
    [InlineData("unknown", "PendingResolution", 90_000_000L)]
    [InlineData("timeout", "PendingResolution", 90_000_000L)]
    public async Task Unsuccessful_checkout_has_no_financial_posting(string simulation, string status, long reserved)
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        var input = new { token, action = simulation == "cancel" ? "cancel" : "pay", simulation };
        await Write(buyer, Me + "/checkout", input);
        await Problem(await Send(buyer, Me + "/checkout", input), System.Net.HttpStatusCode.Conflict);
        // Simulate a worker outage longer than the ordinary reservation TTL.
        clock.Advance(1000);
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RY.Credit.Contracts.ICreditReservationService>().ExpireAsync(50, default);
        await RunOrder(order);
        Assert.Equal(status, await Check<string>("SELECT status FROM orders.purchases"));
        Assert.Equal(reserved, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM ledger.journals"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM lending.loans"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM settlement.payables"));
    }

    [Fact]
    public async Task Successful_payment_survives_missing_period_then_commits_one_complete_purchase()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await Assert.ThrowsAsync<RY.Ledger.Contracts.LedgerException>(() => RunOrder(order));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM payments.evidence"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM payments.consumption"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM lending.loans"));
        Assert.Equal(90_000_000L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        await OpenCyclePeriod();
        await Task.WhenAll(RunOrder(order), RunOrder(order));
        await RunOrder(order);
        Assert.Equal("Confirmed", await Check<string>("SELECT status FROM orders.purchases"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM payments.consumption"));
        Assert.Equal(0L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(90_000_000L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(90_000_000L, await Check<long>("SELECT financed FROM lending.loans"));
        Assert.Equal(4L, await Check<long>("SELECT count(*) FROM lending.installments WHERE original=30000000"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM lending.installments WHERE paid=30000000 AND checkout"));
        Assert.Equal(114_000_000L, await Check<long>("SELECT net FROM settlement.payables"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        Assert.Equal(6_000_000m, await Check<decimal>("SELECT total_credit FROM ledger.balances b JOIN ledger.accounts a ON b.account_id=a.id WHERE a.code='2220' AND b.party_id IS NULL"));
    }
}
