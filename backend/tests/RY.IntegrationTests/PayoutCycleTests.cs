using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Transactions;
using Microsoft.Extensions.DependencyInjection;
using RY.Ledger.Contracts;
using RY.Settlement.Application;
using RY.Settlement.Infrastructure;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private async Task FundSyntheticBank(long amount)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<ILedgerAccountQueryService>();
        var bank = (await accounts.FindAsync("1110"))!;
        var capital = (await accounts.FindAsync("3110"))!;
        await scope.ServiceProvider.GetRequiredService<IFinancialPostingService>().PostAsync(new("Synthetic", "CapitalReceived", "payout-test",
            "payout-test", BusinessDate, "IRR", "Synthetic test capital", [new(bank.Id, "Debit", new(amount)), new(capital.Id, "Credit", new(amount))]));
    }

    [Theory]
    [InlineData("success", "Completed", 114_000_000L)]
    [InlineData("unknown", "PendingResolution", 0L)]
    public async Task Payout_requires_distinct_approval_liquidity_and_verified_outcome(string simulation, string final, long paid)
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await RunOrder(order);
        var merchantId = await Check<Guid>("SELECT merchant_id FROM settlement.payables");
        const string path = "/api/v1/admin/settlement/batches";
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "synthetic-payout");
        var batch = await Write(admin, path, new { merchantId, simulation });
        var id = batch.GetProperty("id").GetGuid();
        Assert.Equal("114000000", batch.GetProperty("amountRial").GetString());
        Assert.Equal(id, (await Write(admin, path, new { merchantId, simulation })).GetProperty("id").GetGuid());
        await Problem(await Send(admin, $"{path}/{id}/approve"), HttpStatusCode.Forbidden);

        await using (var scope = api.Services.CreateAsyncScope())
        {
            using var tx = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
            await scope.ServiceProvider.GetRequiredService<IPayouts>().Approve(Guid.NewGuid(), id, default);
            tx.Complete();
        }
        async Task Process()
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Payouts>().Process(id, default);
        }
        await Process();
        Assert.Equal("Approved", await Check<string>("SELECT status FROM settlement.payout_batches"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM payments.provider_attempts a JOIN payments.intents i ON i.id=a.intent_id WHERE i.purpose='MerchantPayout'"));
        await FundSyntheticBank(200_000_000);
        await Process();
        Assert.Equal("Active", await Check<string>("SELECT state FROM ledger.operating_cash_holds"));
        var unresolvedHolds = await admin.GetFromJsonAsync<JsonElement[]>("/api/v1/admin/finance/cash-holds");
        var visibleHold = Assert.Single(unresolvedHolds!);
        Assert.Equal("Settlement", visibleHold.GetProperty("sourceModule").GetString());
        Assert.Equal(id.ToString("N"), visibleHold.GetProperty("reference").GetString());
        Assert.Equal("114000000", visibleHold.GetProperty("amountRial").GetString());
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<ILedgerAccountQueryService>();
            var bank = (await accounts.FindAsync("1110"))!;
            var capital = (await accounts.FindAsync("3110"))!;
            var denied = await Assert.ThrowsAsync<LedgerException>(() => scope.ServiceProvider.GetRequiredService<IFinancialPostingService>()
                .PostAsync(new("Synthetic", "CompetingDebit", "competing", "competing", BusinessDate, "IRR", "Competing synthetic debit",
                    [new(capital.Id, "Debit", new(87_000_000)), new(bank.Id, "Credit", new(87_000_000))])));
            Assert.Equal("ledger.cash_held", denied.Code);
        }
        await Task.WhenAll(Process(), Process());
        await Process();
        Assert.Equal(final, await Check<string>("SELECT status FROM settlement.payout_batches"));
        Assert.Equal(paid, await Check<long>("SELECT paid FROM settlement.payables"));
        Assert.Equal(paid == 0, await Check<bool>("SELECT held FROM settlement.payables"));
        Assert.Equal(paid == 0 ? "Active" : "Consumed", await Check<string>("SELECT state FROM ledger.operating_cash_holds"));
        Assert.Equal(paid == 0 ? 2 : 3, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
    }
}
