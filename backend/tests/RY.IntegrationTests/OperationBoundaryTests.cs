using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Infrastructure;
using RY.Products.Application;
using RY.Products.Contracts;
using RY.Risk.Application;
using RY.Risk.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    private static TransactionScope OperationTransaction() => new(TransactionScopeOption.RequiresNew,
        new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);

    [Fact]
    public async Task Concurrent_application_requests_have_one_durable_draft()
    {
        var identity = Guid.NewGuid();
        var customer = facts.Customers[identity] = Guid.NewGuid();
        var terms = await InScope<ProductCatalog, ProductTerms>(async catalog =>
            (await catalog.ListEffectiveAsync(clock.GetUtcNow(), default)).Single(p => p.Code == "RY-BNPL-4"));
        facts.Products[terms.VersionId] = terms;
        var results = await Race(4, async _ =>
        {
            try
            {
                using var tx = OperationTransaction();
                var result = await InScope<CreditApplicationWorkflow, CreditApplicationView>(service =>
                    service.SaveDraft(null, customer, identity, new(terms.ProductId, terms.VersionId, "Individual",
                        null, null, null, "100000000", null), default));
                tx.Complete();
                return result.Id;
            }
            catch (CreditApplicationException ex) when (ex.Code.Contains("DUPLICATE", StringComparison.OrdinalIgnoreCase)) { return Guid.Empty; }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" }) { return Guid.Empty; }
        });
        Assert.Single(results, id => id != Guid.Empty);
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM credit.applications"));
        Assert.Equal(0L, await Scalar<long>("SELECT count(*) FROM credit.facilities"));
    }

    [Fact]
    public async Task Policy_edit_and_product_activation_wait_for_assessment_and_eligibility()
    {
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var products = sp.GetRequiredService<ProductCatalog>();
        var existing = (await products.ListEffectiveAsync(clock.GetUtcNow(), default)).Single(p => p.Code == "RY-BNPL-4");
        var maker = Guid.NewGuid();
        var product = await products.CreateAsync("RY-RACE", "Race", "Synthetic", "PayInFour", "Individual", default);
        var draft = await products.DraftAsync(product.Id, null, existing, maker, default);
        await products.TransitionVersionAsync(product.Id, draft.Id, "submit", maker, default);
        var policy = (await sp.GetRequiredService<RiskCatalog>().ListAsync(default)).Single(p => p.Code == "RY-DEV-BASELINE");
        Task[] writers;
        using (var tx = OperationTransaction())
        {
            var before = await products.GetVersionAsync(draft.Id, default);
            Assert.Equal("PendingApproval", before!.VersionStatus);
            var input = new RiskFacts(true, true, true, true, true, true, 1, 200, AggregateRemainingRial: 200,
                ExposureAllowed: true, NoIncompatibleFacility: true, NoDuplicateApplication: true, NoManualRestriction: true);
            var assessment = await sp.GetRequiredService<IRiskAssessmentService>().AssessAsync(new(Guid.NewGuid(),
                Guid.NewGuid(), existing.VersionId, existing.RiskPolicyVersionId, 100, input), default);
            Assert.Equal(100, assessment.RecommendedLimitRial);
            using (ExecutionContext.SuppressFlow())
            {
                writers = [Task.Run(async () =>
                {
                    await using var other = host.Services.CreateAsyncScope();
                    await other.ServiceProvider.GetRequiredService<ProductCatalog>().TransitionVersionAsync(product.Id, draft.Id, "approve", Guid.NewGuid(), default);
                }), Task.Run(async () =>
                {
                    await using var other = host.Services.CreateAsyncScope();
                    await other.ServiceProvider.GetRequiredService<RiskCatalog>().SaveDraftAsync(policy.Id, null, clock.GetUtcNow(), null, null, maker, default);
                })];
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using (var observer = new TransactionScope(TransactionScopeOption.Suppress, TransactionScopeAsyncFlowOption.Enabled))
            while (await Scalar<long>("SELECT count(*) FROM pg_locks WHERE NOT granted AND locktype='transactionid' AND pid IN (SELECT pid FROM pg_stat_activity WHERE datname=current_database())") < 2)
            {
                foreach (var writer in writers.Where(w => w.IsCompleted)) { await writer; Assert.Fail("Concurrent write escaped guard"); }
                await Task.Delay(50, timeout.Token);
            }
            tx.Complete();
        }
        await Task.WhenAll(writers);
        Assert.Equal("Active", (await products.GetVersionAsync(draft.Id, default))!.VersionStatus);
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM risk.assessments"));
    }

    [Fact]
    public async Task Unavailable_verifiers_never_attest_a_reference()
    {
        var evidence = new UnavailableCreditEvidence();
        Assert.Null(await evidence.VerifyAsync(new(Guid.NewGuid(), Guid.NewGuid(), "unknown", "unknown", "unknown"), 30_000_000, default));
        Assert.False(await evidence.VerifyAsync(new(Guid.NewGuid(), Guid.NewGuid(), 30_000_000, "unknown", "unknown"), false, default));
    }
}
