using System.Net;
using System.Transactions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using RY.Treasury.Application;
using RY.Treasury.Contracts;
using RY.Treasury.Infrastructure;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    [Fact]
    public async Task Verified_mixed_funding_and_allocation_contention_preserve_cash_and_commitment()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        await OpenCyclePeriod();
        const string treasury = "/api/v1/admin/treasury";
        foreach (var type in new[] { "InternalCapital", "ExternalBank" })
        {
            var source = await Write(admin, treasury + "/sources", new { code = type, name = "Synthetic source", type,
                agreementReference = "dev-only", effectiveFrom = BusinessDate, effectiveTo = BusinessDate.AddDays(20),
                ceilingRial = "1000000000", annualCostBasisPoints = 0 });
            admin.DefaultRequestHeaders.Remove("Idempotency-Key");
            admin.DefaultRequestHeaders.Add("Idempotency-Key", "synthetic-receipt");
            var transfer = await Write(admin, treasury + "/transfers", new { sourceId = source.GetProperty("id"), amountRial = "100000000" });
            var id = transfer.GetProperty("id").GetGuid();
            await Problem(await Send(admin, $"{treasury}/transfers/{id}/approve"), HttpStatusCode.Forbidden);
            await using (var scope = api.Services.CreateAsyncScope())
            {
                using var tx = new TransactionScope(TransactionScopeOption.Required,
                    new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
                await scope.ServiceProvider.GetRequiredService<ITreasuryOperations>().Approve(Guid.NewGuid(), id, default);
                tx.Complete();
            }
            async Task Process()
            {
                await using var scope = api.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TreasuryOperations>().Process(id, default);
            }
            await Process();
            await Task.WhenAll(Process(), Process());
        }
        Assert.Equal(2L, await Check<long>("SELECT count(*) FROM treasury.funding_transfers WHERE status='Completed'"));
        Assert.Equal(200_000_000m, await Check<decimal>("SELECT total_debit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='1110' AND party_id IS NULL"));
        var config = api.Services.GetRequiredService<IConfiguration>();
        config["Treasury:AllocationPolicy"] = "Proportional";
        async Task<bool> Allocate()
        {
            try
            {
                await using var scope = api.Services.CreateAsyncScope();
                using var tx = new TransactionScope(TransactionScopeOption.Required,
                    new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
                await scope.ServiceProvider.GetRequiredService<IPurchaseFunding>().AllocateAsync(Guid.NewGuid(), 114_000_000, BusinessDate, default);
                tx.Complete();
                return true;
            }
            catch (TreasuryError ex) when (ex.Message == "treasury.insufficient_funding") { return false; }
        }
        Assert.Single(await Task.WhenAll(Allocate(), Allocate()), x => x);
        Assert.Equal(45_600_000L, await Check<long>("SELECT allocated FROM treasury.funding_sources WHERE type='InternalCapital'"));
        Assert.Equal(68_400_000L, await Check<long>("SELECT allocated FROM treasury.funding_sources WHERE type='ExternalBank'"));
        Assert.Equal(2L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
    }
}
