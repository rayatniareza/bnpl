using System.Transactions;
using System.Globalization;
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
    public async Task Fixed_quote_is_read_only_scoped_and_rechecked_before_writes()
    {
        var actor = Guid.NewGuid();
        var customer = facts.Customers[actor] = Guid.NewGuid();
        var other = facts.Customers[Guid.NewGuid()] = Guid.NewGuid();
        var terms = await InScope<ProductCatalog, ProductTerms>(async catalog =>
            (await catalog.ListEffectiveAsync(clock.GetUtcNow(), default)).Single(p => p.Code == "RY-BNPL-4"));
        facts.Products[terms.VersionId] = terms;
        var offer = Assert.Single(await InScope<CreditApplicationWorkflow, CreditOffer[]>(wf => wf.Offers(customer, default)));
        Assert.True(offer.Eligible);
        Assert.Equal(offer.MaximumCreditLimitRial, offer.MaximumEligibleAmountRial);
        Assert.NotNull(offer.MaximumEligibleAmountRial);
        var input = new ApplicationInput(terms.ProductId, terms.VersionId, "Individual", null, null, null,
            offer.MaximumEligibleAmountRial, null, RequireMaximumEligibleAmount: true);
        var wrong = input with { RequestedAmountRial = terms.MinimumCreditLimitRial.ToString(CultureInfo.InvariantCulture) };
        Assert.Equal("credit.application_quote_changed", (await Assert.ThrowsAsync<CreditApplicationException>(() =>
            Write(wf => wf.SaveDraft(null, customer, actor, wrong, default)))).Code);
        var draft = await Write(wf => wf.SaveDraft(null, customer, actor, input, default));
        Assert.Equal(input.RequestedAmountRial, draft.RequestedAmountRial);
        Assert.True(draft.RequiresMaximumEligibleAmount);
        Assert.Equal("credit.application_quote_changed", (await Assert.ThrowsAsync<CreditApplicationException>(() =>
            Write(wf => wf.SaveDraft(draft.Id, customer, actor, wrong with { Version = draft.Version, RequireMaximumEligibleAmount = false }, default)))).Code);
        var duplicate = Assert.Single(await InScope<CreditApplicationWorkflow, CreditOffer[]>(wf => wf.Offers(customer, default)));
        Assert.Null(duplicate.MaximumEligibleAmountRial);
        Assert.Contains("DUPLICATE_APPLICATION", duplicate.ReasonCodes);
        var own = await InScope<CreditApplicationWorkflow, CreditOffer>(wf => wf.ApplicationOffer(draft.Id, customer, default));
        Assert.Equal(input.RequestedAmountRial, own.MaximumEligibleAmountRial);
        Assert.Equal(404, (await Assert.ThrowsAsync<CreditApplicationException>(() => InScope<CreditApplicationWorkflow, CreditOffer>(
            wf => wf.ApplicationOffer(draft.Id, other, default)))).Status);
        Assert.Equal("credit.terms_acceptance_required", (await Assert.ThrowsAsync<CreditApplicationException>(() =>
            Write(wf => wf.Submit(draft.Id, customer, actor, new(draft.Version, false, true), default)))).Code);

        facts.Products[terms.VersionId] = terms with { MaximumCreditLimitRial = terms.MaximumCreditLimitRial - 1 };
        Assert.Equal("credit.application_amount_out_of_bounds", (await Assert.ThrowsAsync<CreditApplicationException>(() =>
            Write(wf => wf.Submit(draft.Id, customer, actor, new(draft.Version, true), default)))).Code);
        Assert.Equal(0L, await Scalar<long>("SELECT count(*) FROM risk.assessments"));
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM credit.applications"));

        var saved = await InScope<CreditApplicationWorkflow, CreditApplicationView?>(wf => wf.GetAsync(draft.Id, customer));
        Assert.NotNull(saved);
        Assert.Equal(draft.Version, saved.Version);
        Assert.Equal("Draft", saved.Status);

        async Task<CreditApplicationView> Write(Func<CreditApplicationWorkflow, Task<CreditApplicationView>> command)
        {
            using var tx = OperationTransaction();
            var result = await InScope(command);
            tx.Complete();
            return result;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Quoted_submission_uses_one_instant_at_the_policy_expiry_boundary(bool fixedAmount)
    {
        var actor = Guid.NewGuid();
        var customer = facts.Customers[actor] = Guid.NewGuid();
        var now = clock.GetUtcNow();
        var policy = await InScope<RiskCatalog, Guid>(async catalog =>
        {
            var p = await catalog.CreateAsync("RY-QUOTED", "Quote expiry", null, actor, default);
            var v = await catalog.SaveDraftAsync(p.Id, null, now.AddMinutes(-1), now.AddSeconds(1), null, actor, default);
            await catalog.TransitionVersionAsync(p.Id, v.Id, "submit", actor, default);
            await catalog.TransitionVersionAsync(p.Id, v.Id, "approve", Guid.NewGuid(), default);
            return v.Id;
        });
        var terms = await InScope<ProductCatalog, ProductTerms>(async catalog =>
            (await catalog.ListEffectiveAsync(now, default)).Single(p => p.Code == "RY-BNPL-4"));
        facts.Products[terms.VersionId] = terms with { RiskPolicyVersionId = policy };
        var amount = (fixedAmount ? terms.MaximumCreditLimitRial : terms.MinimumCreditLimitRial).ToString(CultureInfo.InvariantCulture);
        CreditApplicationView draft;
        using (var tx = OperationTransaction())
        {
            draft = await InScope<CreditApplicationWorkflow, CreditApplicationView>(wf => wf.SaveDraft(null, customer, actor,
                new(terms.ProductId, terms.VersionId, "Individual", null, null, null, amount, null, fixedAmount), default));
            Assert.Equal(fixedAmount, draft.RequiresMaximumEligibleAmount);
            tx.Complete();
        }

        // The workflow has sampled its instant, but crossing expiry here must not change Risk's instant.
        facts.OnLockedCustomerLookup = () => clock.Advance(TimeSpan.FromSeconds(2));
        using (var tx = OperationTransaction())
        {
            var submitted = await InScope<CreditApplicationWorkflow, CreditApplicationView>(wf => wf.Submit(draft.Id, customer, actor,
                new(draft.Version, true, RequireCurrentEligibility: !fixedAmount), default));
            Assert.Equal("PendingReview", submitted.Status);
            Assert.Equal(now, submitted.SubmittedAtUtc);
            Assert.Equal(amount, submitted.RequestedAmountRial);
            tx.Complete();
        }
        Assert.True(clock.GetUtcNow() > now.AddSeconds(1));
        var assessment = Assert.Single(await InScope<RiskAssessments, RiskAssessmentResult[]>(r => r.ListAsync(draft.Id, 1, 10, default)));
        Assert.Equal(now, assessment.AssessedAt);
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
