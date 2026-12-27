using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RY.Ledger.Application;
using RY.Lending.Infrastructure;
using RY.Orders.Infrastructure;
using RY.Payments.Infrastructure;
using RY.Collections.Infrastructure;
using RY.Settlement.Application;
using RY.Settlement.Infrastructure;
using RY.Treasury.Application;
using RY.Treasury.Infrastructure;
using Microsoft.Extensions.Configuration;
using System.Transactions;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    [Fact]
    public async Task Verified_receipt_after_reservation_deadline_posts_refund_liability_without_credit_draw()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        api.Services.GetRequiredService<IConfiguration>()["Credit:ReservationDurationSeconds"] = "30";
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "delayed" });
        clock.Advance(60);
        await RunOrder(order); // Commit independently observed receipt.
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM payments.evidence"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM payments.consumption"));
        await Task.WhenAll(RunOrder(order), RunOrder(order));
        await RunOrder(order);
        Assert.Equal("LatePaymentRefundDue", await Check<string>("SELECT status FROM orders.purchases"));
        Assert.Equal(0L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM lending.loans"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM settlement.payables"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM payments.consumption"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        Assert.Equal(30_000_000m, await Check<decimal>("SELECT b.total_credit-b.total_debit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='2120' AND b.party_id IS NULL"));
        const string recovery = "/api/v1/admin/orders/late-receipts";
        var claim = Assert.Single((await admin.GetFromJsonAsync<JsonElement[]>(recovery))!);
        Assert.Equal("CashApproval", claim.GetProperty("status").GetString());
        var refundId = claim.GetProperty("id").GetGuid();
        var path = $"{recovery}/{refundId}/authorize";
        await Problem(await Send(buyer, path), System.Net.HttpStatusCode.Forbidden);
        Assert.Equal("CashPending", (await Write(admin, path)).GetProperty("status").GetString());
        Assert.Equal("CashPending", (await Write(admin, path)).GetProperty("status").GetString());
        await FundSyntheticBank(30_000_000);
        for (var n = 0; n < 3; n++)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Refunds>().Process(refundId, default);
        }
        Assert.Equal("Completed", await Check<string>("SELECT status FROM orders.refunds"));
        Assert.Equal("Consumed", await Check<string>("SELECT state FROM ledger.operating_cash_holds"));
        Assert.Equal(0m, await Check<decimal>("SELECT b.total_credit-b.total_debit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='2120' AND b.party_id IS NULL"));
        Assert.Equal(3L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
    }

    [Fact]
    public async Task Merchant_cancellation_after_reservation_closes_intent_and_releases_capacity_once()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        var merchant = await Check<Guid>("SELECT merchant_id FROM orders.purchases");
        var path = $"{Portal}/orders/{order}/cancel?merchantId={merchant}";
        Assert.Equal("CancelRequested", (await Write(seller, path)).GetProperty("status").GetString());
        await Problem(await Send(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" }),
            System.Net.HttpStatusCode.Conflict);
        await Task.WhenAll(RunOrder(order), RunOrder(order));
        Assert.Equal("Cancelled", (await Write(seller, path)).GetProperty("status").GetString());
        Assert.Equal("Cancelled", await Check<string>("SELECT status FROM payments.intents"));
        Assert.Equal(0L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM credit.movements WHERE movement_type='ReservationReleased'"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM ledger.journals"));
    }

    [Fact]
    public async Task Refund_after_merchant_payout_and_partial_repayment_preserves_both_histories()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await FundSyntheticBank(200_000_000);
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await RunOrder(order);
        var merchantId = await Check<Guid>("SELECT merchant_id FROM settlement.payables");
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "settle-before-return");
        var batch = await Write(admin, "/api/v1/admin/settlement/batches", new { merchantId });
        var batchId = batch.GetProperty("id").GetGuid();
        await using (var scope = api.Services.CreateAsyncScope())
        {
            using var tx = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
            await scope.ServiceProvider.GetRequiredService<IPayouts>().Approve(Guid.NewGuid(), batchId, default);
            tx.Complete();
        }
        for (var n = 0; n < 2; n++)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Payouts>().Process(batchId, default);
        }
        Assert.Equal(114_000_000L, await Check<long>("SELECT paid FROM settlement.payables"));
        var loan = await Check<Guid>("SELECT id FROM lending.loans");
        buyer.DefaultRequestHeaders.Add("Idempotency-Key", "repay-before-return");
        var repayment = await Write(buyer, $"{Me}/loans/{loan}/repayments", new { amountRial = "30000000", mode = "Single" });
        await using (var scope = api.Services.CreateAsyncScope())
            await RepaymentWorker.Apply(scope.ServiceProvider, repayment.GetProperty("id").GetGuid(), default);

        seller.DefaultRequestHeaders.Remove("Idempotency-Key");
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "return-after-payout");
        var refund = await Write(seller, $"{Portal}/orders/{order}/refunds?merchantId={merchantId}",
            new { amountRial = "120000000", reason = "Synthetic return after settlement", simulation = "success" });
        var refundId = refund.GetProperty("id").GetGuid();
        for (var n = 0; n < 4; n++)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Refunds>().Process(refundId, default);
        }
        Assert.Equal("Completed", await Check<string>("SELECT status FROM orders.refunds"));
        Assert.Equal(60_000_000L, await Check<long>("SELECT principal FROM orders.refunds"));
        Assert.Equal(60_000_000L, await Check<long>("SELECT cash FROM orders.refunds"));
        Assert.Equal(30_000_000L, await Check<long>("SELECT repaid FROM lending.loans"));
        Assert.Equal(0L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(114_000_000L, await Check<long>("SELECT paid FROM settlement.payables"));
        Assert.Equal(114_000_000L, await Check<long>("SELECT adjusted FROM settlement.payables"));
        Assert.Equal(2L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Consumed'"));
        // Capital receipt, purchase, payout, repayment, refund correction and refund disbursement.
        Assert.Equal(6L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        var controls = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/reconciliation/controls");
        Assert.Equal(0, controls.GetProperty("unappliedEvidenceCount").GetInt64());
        var totals = controls.GetProperty("controls").EnumerateArray().ToArray();
        Assert.All(totals, x => Assert.True(x.GetProperty("matches").GetBoolean(), x.ToString()));
        Assert.Equal("114000000", totals.Single(x => x.GetProperty("name").GetString() == "MerchantReceivable").GetProperty("observedRial").GetString());
    }

    [Fact]
    public async Task Repeated_collection_scan_opens_one_case_per_overdue_installment_and_clears_after_repayment()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await RunOrder(order);
        var loan = await Check<Guid>("SELECT id FROM lending.loans");
        var repay = $"{Me}/loans/{loan}/repayments";
        buyer.DefaultRequestHeaders.Add("Idempotency-Key", "collections-early-settlement");
        var request = await Write(buyer, repay, new { amountRial = "90000000", mode = "Early" });
        var id = request.GetProperty("id").GetGuid();
        clock.Advance(120 * 24 * 3600);
        async Task Scan()
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<CollectionDesk>().Process(Guid.Empty, Guid.Empty, default);
        }
        await Task.WhenAll(Scan(), Scan());
        await Scan();
        Assert.Equal(3L, await Check<long>("SELECT count(*) FROM collections.cases WHERE cleared_at_utc IS NULL"));
        Assert.Equal(3L, await Check<long>("SELECT count(*) FROM notifications.inbox WHERE kind='InstallmentOverdue'"));
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var ledger = scope.ServiceProvider.GetRequiredService<IManualLedger>();
            await ledger.CreatePeriodAsync(new("COLLECT", "Synthetic collections period", BusinessDate, BusinessDate.AddDays(30)),
                new(Guid.NewGuid(), "Synthetic finance admin", true), default);
            await RepaymentWorker.Apply(scope.ServiceProvider, id, default);
        }
        await Scan();
        await Scan();
        Assert.Equal(3L, await Check<long>("SELECT count(*) FROM collections.cases WHERE cleared_at_utc IS NOT NULL"));
        Assert.Equal(3L, await Check<long>("SELECT count(*) FROM notifications.inbox WHERE kind='InstallmentOverdue'"));
        Assert.Equal(0L, await Check<long>("SELECT financed-repaid-refunded FROM lending.loans"));
    }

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

    private async Task<(Guid Order, string Token)> BeginCheckout(HttpClient admin, HttpClient customer, HttpClient seller, bool includeItems = false)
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
            amountRial = includeItems ? "119999999" : "120000000", validMinutes = 60,
            items = includeItems ? new[] { new { productReference = "ITEM-1", description = "Synthetic item", quantity = 3,
                unitPriceRial = "40000000", discountRial = "1" } } : null
        });
        var token = order.GetProperty("checkoutToken").GetString()!;
        var checkout = Me + "/checkout";
        var preview = await Write(customer, checkout, new { token, action = "inspect" });
        var option = Assert.Single(preview.GetProperty("options").EnumerateArray());
        Assert.Equal(includeItems ? "29999999" : "30000000", option.GetProperty("initialRial").GetString());
        var input = new { token, action = "accept", acceptTerms = true, facilityId = option.GetProperty("facilityId"), productVersionId = option.GetProperty("productVersionId") };
        await Write(customer, checkout, input);
        await Write(customer, checkout, input);
        var sale = order.GetProperty("id").GetGuid();
        await RunOrder(sale);
        Assert.Equal(90_000_000L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        return (sale, token);
    }

    [Fact]
    public async Task Item_refunds_allocate_quantity_and_rounding_cumulatively_without_over_refund()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller, includeItems: true);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await RunOrder(order);
        var merchant = await Check<Guid>("SELECT merchant_id FROM orders.purchases");
        await FundSyntheticBank(100_000_000);
        var path = $"{Portal}/orders/{order}/refunds?merchantId={merchant}";
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "item-refund-1");
        var firstInput = new { reason = "Synthetic item return", simulation = "success", items = new[] { new { productReference = "ITEM-1", quantity = 1 } } };
        var first = await Write(seller, path, firstInput);
        Assert.Equal("39999999", first.GetProperty("grossRial").GetString());
        Assert.Equal(first.GetProperty("id").GetGuid(), (await Write(seller, path, firstInput)).GetProperty("id").GetGuid());
        var firstId = first.GetProperty("id").GetGuid();
        await ApplyRefund(firstId);
        await ApplyRefund(firstId);
        await ApplyRefund(firstId);

        seller.DefaultRequestHeaders.Remove("Idempotency-Key");
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "item-refund-2");
        var secondInput = new { reason = "Synthetic remaining item return", simulation = "success", items = new[] { new { productReference = "ITEM-1", quantity = 2 } } };
        var second = await Write(seller, path, secondInput);
        Assert.Equal("80000000", second.GetProperty("grossRial").GetString());
        var secondId = second.GetProperty("id").GetGuid();
        await ApplyRefund(secondId);
        await ApplyRefund(secondId);
        await ApplyRefund(secondId);
        await ApplyRefund(secondId);
        await ApplyRefund(secondId);
        seller.DefaultRequestHeaders.Remove("Idempotency-Key");
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "item-refund-overrun");
        await Problem(await Send(seller, path, new { reason = "Over return", items = new[] { new { productReference = "ITEM-1", quantity = 1 } } }),
            System.Net.HttpStatusCode.Conflict);
        Assert.Equal(119_999_999m, await Check<decimal>("SELECT sum(gross) FROM orders.refunds"));
        Assert.Equal(6_000_000m, await Check<decimal>("SELECT sum(commission) FROM orders.refunds"));
        Assert.Equal(90_000_000L, await Check<long>("SELECT refunded FROM lending.loans"));
        Assert.Equal(0L, await Check<long>("SELECT financed - repaid - refunded FROM lending.loans"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Active'"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Consumed'"));
        Assert.Equal(113_999_999L, await Check<long>("SELECT adjusted FROM settlement.payables"));
        Assert.Equal(0L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(0m, await Check<decimal>("SELECT coalesce(sum(b.total_credit-b.total_debit),0) FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='2120' AND b.party_id IS NULL"));
        Assert.Equal(5L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));

        async Task ApplyRefund(Guid id)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Refunds>().Process(id, default);
        }
    }

    private async Task OpenCyclePeriod()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<IManualLedger>();
        await ledger.CreatePeriodAsync(new("CYCLE", "Cycle period", BusinessDate, BusinessDate.AddDays(30)),
            new(Guid.NewGuid(), "Synthetic finance admin", true), default);
    }

    [Theory]
    [InlineData("40000000", "success", 40_000_000L, 0L, 2_000_000L, "Completed")]
    [InlineData("120000000", "failure", 90_000_000L, 30_000_000L, 6_000_000L, "CashFailed")]
    [InlineData("120000000", "unknown", 90_000_000L, 30_000_000L, 6_000_000L, "CashPending")]
    public async Task Commercial_refund_and_external_payment_have_separate_effects(string amount, string mode,
        long principal, long cash, long commission, string outcome)
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await RunOrder(order);
        var merchant = await Check<Guid>("SELECT merchant_id FROM orders.purchases");
        if (cash > 0) await FundSyntheticBank(30_000_000);
        seller.DefaultRequestHeaders.Remove("Idempotency-Key");
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "synthetic-refund-1");
        var path = $"{Portal}/orders/{order}/refunds?merchantId={merchant}";
        var request = new { amountRial = amount, reason = "Synthetic return", simulation = mode };
        var id = (await Write(seller, path, request)).GetProperty("id").GetGuid();
        Assert.Equal(id, (await Write(seller, path, request)).GetProperty("id").GetGuid());
        async Task Apply()
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Refunds>().Process(id, default);
        }
        await Task.WhenAll(Apply(), Apply());
        await Apply();
        Assert.Equal(outcome, await Check<string>("SELECT status FROM orders.refunds"));
        var refund = Assert.Single((await seller.GetFromJsonAsync<JsonElement[]>(path))!);
        Assert.Equal(id, refund.GetProperty("id").GetGuid());
        Assert.Equal(outcome, refund.GetProperty("status").GetString());
        using var outsider = Browser(MerchantOrigin);
        using var unauthorized = await outsider.GetAsync(path);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(principal, await Check<long>("SELECT refunded FROM lending.loans"));
        Assert.Equal(90_000_000 - principal, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(commission, await Check<long>("SELECT commission FROM orders.refunds"));
        Assert.Equal(long.Parse(amount, System.Globalization.CultureInfo.InvariantCulture) - commission,
            await Check<long>("SELECT adjusted FROM settlement.payables"));
        Assert.Equal(cash, await Check<decimal>("SELECT coalesce(sum(b.total_credit-b.total_debit),0) FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='2120' AND b.party_id IS NULL"));
        Assert.Equal(cash > 0 ? 3L : 2L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        if (mode == "failure")
        {
            Assert.Equal("Released", await Check<string>("SELECT state FROM ledger.operating_cash_holds"));
            var attemptsPath = $"{Portal}/orders/{order}/refunds/{id}/attempts?merchantId={merchant}";
            var attempts = await seller.GetFromJsonAsync<JsonElement[]>(attemptsPath);
            Assert.Equal("Failed", Assert.Single(attempts!).GetProperty("status").GetString());
            admin.DefaultRequestHeaders.Add("Idempotency-Key", "refund-cash-retry-1");
            var retryInput = new { reason = "Retry verified terminal failure", simulation = "success" };
            var retryResponse = await Send(admin, $"/api/v1/admin/orders/refunds/{id}/retry-cash", retryInput);
            if (!retryResponse.IsSuccessStatusCode) await Problem(retryResponse, HttpStatusCode.Conflict, "refund.retry_unverified_failure");
            var retryResult = await retryResponse.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("CashPending", retryResult.GetProperty("status").GetString());
            Assert.Equal(id, (await Write(admin, $"/api/v1/admin/orders/refunds/{id}/retry-cash", retryInput)).GetProperty("id").GetGuid());
            await Apply();
            await Apply();
            await Apply();
            Assert.Equal("Completed", await Check<string>("SELECT status FROM orders.refunds"));
            attempts = await seller.GetFromJsonAsync<JsonElement[]>(attemptsPath);
            Assert.Equal(new[] { "Failed", "Applied" }, attempts!.OrderBy(x => x.GetProperty("attempt").GetInt32())
                .Select(x => x.GetProperty("status").GetString()));
            Assert.Equal(0m, await Check<decimal>("SELECT coalesce(sum(b.total_credit-b.total_debit),0) FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='2120' AND b.party_id IS NULL"));
            Assert.Equal(4L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
            Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Released'"));
            Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Consumed'"));
            Assert.Equal(2L, await Check<long>("SELECT count(*) FROM payments.provider_attempts a JOIN payments.intents i ON i.id=a.intent_id WHERE i.purpose='CustomerRefund'"));
        }
        else if (mode == "unknown")
        {
            Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Active'"));
            var intentId = await Check<Guid>("SELECT intent_id FROM orders.refunds");
            admin.DefaultRequestHeaders.Add("Idempotency-Key", "resolve-unknown-refund-1");
            var resolutionInput = new { outcome = "Succeeded", reason = "Synthetic refund receipt was verified" };
            var resolution = await Write(admin, $"/api/v1/admin/payments/{intentId}/resolve", resolutionInput);
            await using (var scope = api.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<ManualPaymentResolution>().Apply(resolution.GetProperty("id").GetGuid(), default);
            await Apply();
            Assert.Equal("Completed", await Check<string>("SELECT status FROM orders.refunds"));
            Assert.Equal(0m, await Check<decimal>("SELECT coalesce(sum(b.total_credit-b.total_debit),0) FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='2120' AND b.party_id IS NULL"));
            Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.operating_cash_holds WHERE state='Consumed'"));
            Assert.Equal(4L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        }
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
    public async Task Authorized_unknown_payment_resolution_is_persisted_then_applied_by_worker()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "unknown" });
        await RunOrder(order);
        var intentId = await Check<Guid>("SELECT id FROM payments.intents WHERE purpose='PurchaseInitialPayment'");
        Assert.Equal("PendingResolution", await Check<string>($"SELECT status FROM payments.intents WHERE id='{intentId}'"));
        Assert.Equal(90_000_000L, await Check<long>("SELECT reserved_amount_rial FROM credit.facilities"));
        Assert.Equal(0L, await Check<long>("SELECT count(*) FROM ledger.journals"));
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "resolve-unknown-purchase-1");
        var resolutionInput = new { outcome = "Succeeded", reason = "Synthetic provider inquiry confirmed the exact receipt" };
        var request = await Write(admin, $"/api/v1/admin/payments/{intentId}/resolve", resolutionInput);
        Assert.Equal("Requested", request.GetProperty("status").GetString());
        Assert.Equal(request.GetProperty("id").GetGuid(), (await Write(admin, $"/api/v1/admin/payments/{intentId}/resolve", resolutionInput)).GetProperty("id").GetGuid());
        Assert.Equal(request.GetProperty("id").GetGuid(), Assert.Single((await admin.GetFromJsonAsync<JsonElement[]>("/api/v1/admin/payments/resolutions?status=Requested"))!)
            .GetProperty("id").GetGuid());
        await Problem(await Send(admin, $"/api/v1/admin/payments/{intentId}/resolve", new { outcome = "Failed", reason = "Conflicting terminal result" }),
            HttpStatusCode.Conflict, "payment.resolution_conflicting_key");
        Assert.Equal("PendingResolution", await Check<string>($"SELECT status FROM payments.intents WHERE id='{intentId}'"));
        await using (var scope = api.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ManualPaymentResolution>().Apply(request.GetProperty("id").GetGuid(), default);
        Assert.Equal("Succeeded", await Check<string>($"SELECT status FROM payments.intents WHERE id='{intentId}'"));
        Assert.Equal("RY-OPS", await Check<string>($"SELECT provider FROM payments.evidence WHERE intent_id='{intentId}'"));
        Assert.Equal(2L, await Check<long>($"SELECT count(*) FROM payments.provider_attempts WHERE intent_id='{intentId}'"));
        Assert.Equal(0L, await Check<long>($"SELECT count(*) FROM payments.consumption WHERE evidence_id=(SELECT id FROM payments.evidence WHERE intent_id='{intentId}')"));
        await RunOrder(order);
        await RunOrder(order);
        Assert.Equal("Confirmed", await Check<string>($"SELECT status FROM orders.purchases WHERE id='{order}'"));
        Assert.Equal(90_000_000L, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
        Assert.Equal(90_000_000m, await Check<decimal>("SELECT total_debit-total_credit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='1210' AND b.party_id IS NULL"));
        Assert.Equal(1L, await Check<long>($"SELECT count(*) FROM payments.consumption c JOIN payments.evidence e ON e.id=c.evidence_id WHERE e.intent_id='{intentId}'"));
    }

    [Fact]
    public async Task Delayed_provider_receipt_supersedes_a_queued_conflicting_resolution()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "delayed" });
        var intent = await Check<Guid>("SELECT id FROM payments.intents WHERE purpose='PurchaseInitialPayment'");
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "resolve-before-delayed-receipt");
        var decision = await Write(admin, $"/api/v1/admin/payments/{intent}/resolve",
            new { outcome = "Failed", reason = "Synthetic operator inquiry did not see a receipt" });
        var resolution = decision.GetProperty("id").GetGuid();
        clock.Advance(6);
        await RunOrder(order);
        Assert.Equal("RY-SIM", await Check<string>("SELECT provider FROM payments.evidence"));
        for (var n = 0; n < 2; n++)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ManualPaymentResolution>().Apply(resolution, default);
        }
        Assert.Equal("Superseded", await Check<string>("SELECT status FROM payments.resolutions"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM payments.provider_attempts"));
        await RunOrder(order);
        await RunOrder(order);
        Assert.Equal("Confirmed", await Check<string>("SELECT status FROM orders.purchases"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM payments.consumption"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
    }

    [Fact]
    public async Task Successful_payment_survives_missing_period_then_commits_one_complete_purchase()
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        var purchases = Me + "/purchases";
        Assert.Empty((await buyer.GetFromJsonAsync<JsonElement>(purchases)).GetProperty("items").EnumerateArray());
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
        var salesMerchant = await Check<Guid>("SELECT merchant_id FROM orders.purchases");
        var overviewPath = $"/api/v1/merchant/orders/overview?merchantId={salesMerchant}&days=7";
        var overview = await seller.GetFromJsonAsync<JsonElement>(overviewPath);
        Assert.Equal(1L, overview.GetProperty("confirmedCount").GetInt64());
        Assert.Equal(0L, overview.GetProperty("pendingCount").GetInt64());
        Assert.Equal("120000000", overview.GetProperty("grossRial").GetString());
        Assert.Equal("6000000", overview.GetProperty("originalCommissionRial").GetString());
        Assert.Equal("114000000", overview.GetProperty("originalNetRial").GetString());
        var recentSale = Assert.Single(overview.GetProperty("recent").EnumerateArray());
        Assert.Equal(order, recentSale.GetProperty("id").GetGuid());
        Assert.False(recentSale.TryGetProperty("checkoutToken", out _));
        var saleList = $"/api/v1/merchant/orders?merchantId={salesMerchant}&confirmed=true";
        var filtered = await seller.GetFromJsonAsync<JsonElement>($"{saleList}&status=Confirmed&reference={recentSale.GetProperty("number").GetString()}");
        Assert.Equal(order, Assert.Single(filtered.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty((await seller.GetFromJsonAsync<JsonElement>($"{saleList}&branchId={Guid.NewGuid()}")).EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await seller.GetAsync($"{saleList}&from=2026-03-02&through=2026-03-01")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await seller.GetAsync($"/api/v1/merchant/orders/overview?merchantId={Guid.NewGuid()}&days=7")).StatusCode);
        var row = Assert.Single((await buyer.GetFromJsonAsync<JsonElement>(purchases)).GetProperty("items").EnumerateArray());
        Assert.Equal(order, row.GetProperty("id").GetGuid());
        Assert.Equal("120000000", row.GetProperty("grossRial").GetString());
        Assert.Equal("30000000", row.GetProperty("initialPaymentRial").GetString());
        Assert.Equal("90000000", row.GetProperty("principalRial").GetString());
        Assert.Equal(await Check<Guid>("SELECT id FROM lending.loans"), row.GetProperty("contractId").GetGuid());
        Assert.False(row.TryGetProperty("checkoutToken", out _));
        Assert.False(row.TryGetProperty("commissionRial", out _));
        Assert.Equal(order, (await buyer.GetFromJsonAsync<JsonElement>($"{purchases}/{order}")).GetProperty("id").GetGuid());
        var receiptPath = $"{purchases}/{order}/initial-payment-receipt";
        var receipt = await buyer.GetFromJsonAsync<JsonElement>(receiptPath);
        Assert.Equal(row.GetProperty("number").GetString(), receipt.GetProperty("orderNumber").GetString());
        Assert.Equal("30000000", receipt.GetProperty("amountRial").GetString());
        Assert.False(string.IsNullOrWhiteSpace(receipt.GetProperty("providerReference").GetString()));
        using var outsider = Browser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await outsider.GetAsync($"{purchases}/{order}")).StatusCode);
        await Login(outsider, "09120000002");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{purchases}/{order}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(receiptPath)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Installment_repayments_apply_once_and_restore_exact_principal(bool settleMerchant)
    {
        using var admin = Browser(AdminOrigin);
        using var buyer = Browser();
        using var seller = Browser(MerchantOrigin);
        var (order, token) = await BeginCheckout(admin, buyer, seller);
        await OpenCyclePeriod();
        async Task ApproveAndFund(string type, string amount)
        {
            const string treasury = "/api/v1/admin/treasury";
            var source = await Write(admin, treasury + "/sources", new { code = type, name = "Synthetic cycle funding", type,
                agreementReference = "cycle-only", effectiveFrom = BusinessDate, effectiveTo = BusinessDate.AddDays(20),
                ceilingRial = amount, annualCostBasisPoints = 0 });
            admin.DefaultRequestHeaders.Remove("Idempotency-Key");
            admin.DefaultRequestHeaders.Add("Idempotency-Key", $"cycle-funding-{type}");
            var transfer = await Write(admin, treasury + "/transfers", new { sourceId = source.GetProperty("id"), amountRial = amount });
            var transferId = transfer.GetProperty("id").GetGuid();
            await using (var scope = api.Services.CreateAsyncScope())
            {
                using var tx = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
                await scope.ServiceProvider.GetRequiredService<ITreasuryOperations>().Approve(Guid.NewGuid(), transferId, default);
                tx.Complete();
            }
            for (var n = 0; n < 2; n++)
            {
                await using var scope = api.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TreasuryOperations>().Process(transferId, default);
            }
        }
        if (settleMerchant)
        {
            await ApproveAndFund("InternalCapital", "50000000");
            await ApproveAndFund("ExternalBank", "70000000");
            api.Services.GetRequiredService<IConfiguration>()["Treasury:AllocationPolicy"] = "Proportional";
        }
        await Write(buyer, Me + "/checkout", new { token, action = "pay", simulation = "success" });
        await RunOrder(order);
        async Task Deposit(Guid receipt)
        {
            var depositPath = $"{Admin}/payments/{receipt}/deposit";
            var queued = await Write(admin, depositPath);
            Assert.Equal(queued.GetProperty("intentId").GetGuid(), (await Write(admin, depositPath)).GetProperty("intentId").GetGuid());
            async Task ProcessDeposit()
            {
                await using var scope = api.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PspDeposits>().Process(receipt, default);
            }
            await ProcessDeposit();
            await Task.WhenAll(ProcessDeposit(), ProcessDeposit());
        }
        if (settleMerchant)
        {
            Assert.Equal(114_000_000m, await Check<decimal>("SELECT sum(amount) FROM treasury.allocations"));
            await Deposit(await Check<Guid>("SELECT id FROM payments.intents WHERE purpose='PurchaseInitialPayment'"));
            var merchantId = await Check<Guid>("SELECT merchant_id FROM settlement.payables");
            admin.DefaultRequestHeaders.Remove("Idempotency-Key");
            admin.DefaultRequestHeaders.Add("Idempotency-Key", "cycle-payout");
            var batch = await Write(admin, "/api/v1/admin/settlement/batches", new { merchantId });
            var batchId = batch.GetProperty("id").GetGuid();
            await using (var scope = api.Services.CreateAsyncScope())
            {
                using var tx = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
                await scope.ServiceProvider.GetRequiredService<IPayouts>().Approve(Guid.NewGuid(), batchId, default);
                tx.Complete();
            }
            for (var n = 0; n < 2; n++)
            {
                await using var scope = api.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Payouts>().Process(batchId, default);
            }
            Assert.Equal(114_000_000L, await Check<long>("SELECT paid FROM settlement.payables"));
            Assert.Equal("Completed", await Check<string>("SELECT status FROM settlement.payout_batches"));
        }
        var loan = await Check<Guid>("SELECT id FROM lending.loans");
        var path = $"{Me}/loans/{loan}/repayments";
        var input = new { amountRial = "30000000", mode = "Single" };
        async Task Apply(Guid id)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await RepaymentWorker.Apply(scope.ServiceProvider, id, default);
        }
        for (var n = 1; n <= 3; n++)
        {
            buyer.DefaultRequestHeaders.Remove("Idempotency-Key");
            buyer.DefaultRequestHeaders.Add("Idempotency-Key", $"installment-{n}");
            var pending = await Write(buyer, path, input);
            var id = pending.GetProperty("id").GetGuid();
            Assert.Equal(id, (await Write(buyer, path, input)).GetProperty("id").GetGuid());
            await Task.WhenAll(Apply(id), Apply(id));
            Assert.Equal((3L - n) * 30_000_000, await Check<long>("SELECT utilized_amount_rial FROM credit.facilities"));
            Assert.Equal(n * 30_000_000L, await Check<long>("SELECT repaid FROM lending.loans"));
        }
        var summary = Assert.Single((await buyer.GetFromJsonAsync<JsonElement[]>($"{Me}/loans?id={loan}"))!);
        Assert.Equal("Settled", summary.GetProperty("status").GetString());
        Assert.Equal("0", summary.GetProperty("outstandingRial").GetString());
        Assert.Equal(3L, await Check<long>("SELECT count(*) FROM lending.allocations"));
        var notices = (await buyer.GetFromJsonAsync<JsonElement[]>($"{Me}/notifications"))!;
        Assert.Single(notices, n => n.GetProperty("kind").GetString() == "PurchaseConfirmed");
        Assert.Equal(3, notices.Count(n => n.GetProperty("kind").GetString() == "RepaymentReceived"));
        var noticeId = notices[0].GetProperty("id").GetGuid();
        using (var read = await Send(buyer, $"{Me}/notifications/{noticeId}/read")) read.EnsureSuccessStatusCode();
        var readNotice = (await buyer.GetFromJsonAsync<JsonElement[]>($"{Me}/notifications"))!.Single(n => n.GetProperty("id").GetGuid() == noticeId);
        Assert.NotEqual(JsonValueKind.Null, readNotice.GetProperty("readAtUtc").ValueKind);
        Assert.Equal(settleMerchant ? 8L : 4L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        Assert.Equal(0m, await Check<decimal>("SELECT total_debit-total_credit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='1210' AND party_id IS NULL"));
        if (!settleMerchant) await Deposit(await Check<Guid>("SELECT id FROM payments.intents WHERE purpose='PurchaseInitialPayment'"));
        foreach (var receipt in new[]
        {
            await Check<Guid>("SELECT intent_id FROM lending.repayments ORDER BY created_at_utc,id LIMIT 1"),
            await Check<Guid>("SELECT intent_id FROM lending.repayments ORDER BY created_at_utc,id OFFSET 1 LIMIT 1"),
            await Check<Guid>("SELECT intent_id FROM lending.repayments ORDER BY created_at_utc,id OFFSET 2 LIMIT 1")
        })
            await Deposit(receipt);
        Assert.Equal(4L, await Check<long>("SELECT count(*) FROM payments.psp_deposits WHERE journal_id IS NOT NULL"));
        Assert.Equal(settleMerchant ? 11L : 8L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
        Assert.Equal(0m, await Check<decimal>("SELECT total_debit-total_credit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='1120' AND party_id IS NULL"));
        Assert.Equal(settleMerchant ? 126_000_000m : 120_000_000m, await Check<decimal>("SELECT total_debit-total_credit FROM ledger.balances b JOIN ledger.accounts a ON a.id=b.account_id WHERE a.code='1110' AND party_id IS NULL"));
        var depositReference = await Check<string>("SELECT provider_reference FROM payments.evidence WHERE purpose='PspDeposit' ORDER BY id LIMIT 1");
        const string reconciliation = "/api/v1/admin/reconciliation";
        var controls = await admin.GetFromJsonAsync<JsonElement>($"{reconciliation}/controls");
        Assert.Equal(0, controls.GetProperty("unappliedEvidenceCount").GetInt64());
        var creditIntegrity = controls.GetProperty("creditIntegrity");
        Assert.True(creditIntegrity.GetProperty("integrity").GetProperty("valid").GetBoolean());
        Assert.True(creditIntegrity.GetProperty("movementCount").GetInt64() > 0);
        var totals = controls.GetProperty("controls").EnumerateArray().ToArray();
        Assert.Equal(6, totals.Length);
        Assert.All(totals, x => Assert.True(x.GetProperty("matches").GetBoolean(), x.ToString()));
        Assert.Equal(settleMerchant ? "0" : "114000000", totals.Single(x => x.GetProperty("name").GetString() == "MerchantPayable").GetProperty("observedRial").GetString());
        var statement = new { kind = "Bank", csv = $"ExternalReference,AmountRial\n{depositReference},1\nNO-SUCH-DEPOSIT,30000000\n" };
        await Problem(await Send(admin, reconciliation + "/statements/preview", new { kind = "Bank",
            csv = $"ExternalReference,AmountRial,Currency\n{depositReference},1,USD\n" }), HttpStatusCode.BadRequest, "reconciliation.currency_unsupported");
        var preview = await Write(admin, reconciliation + "/statements/preview", statement);
        Assert.False(preview.GetProperty("confirmed").GetBoolean());
        var statementId = preview.GetProperty("id").GetGuid();
        Assert.Equal(statementId, (await Write(admin, reconciliation + "/statements/preview", statement)).GetProperty("id").GetGuid());
        var confirmed = await Write(admin, $"{reconciliation}/statements/{statementId}/confirm");
        Assert.True(confirmed.GetProperty("confirmed").GetBoolean());
        Assert.Equal(new[] { "AmountMismatch", "MissingProviderRecord" }, confirmed.GetProperty("rows").EnumerateArray().Select(x => x.GetProperty("status").GetString()));
        const string casePath = "/api/v1/admin/reconciliation/statements/";
        const string investigationReason = "bank_amount_review";
        var caseResult = await Write(admin, $"{casePath}{statementId}/rows/1/investigate", new { reasonCode = investigationReason, note = "Verify the statement amount against provider evidence" });
        Assert.Equal("Investigating", caseResult.GetProperty("status").GetString());
        Assert.Equal("AmountMismatch", confirmed.GetProperty("rows")[0].GetProperty("status").GetString());
        var openCases = await admin.GetFromJsonAsync<JsonElement[]>($"{reconciliation}/cases?status=Investigating");
        Assert.Equal(caseResult.GetProperty("id").GetGuid(), Assert.Single(openCases!).GetProperty("id").GetGuid());
        var resolved = await Write(admin, $"{casePath}{statementId}/rows/1/resolve", new { reasonCode = "statement_source_error", note = "Evidence retained; source discrepancy documented" });
        Assert.Equal("Resolved", resolved.GetProperty("status").GetString());
        Assert.Equal(2, (await admin.GetFromJsonAsync<JsonElement[]>($"{casePath}{statementId}/rows/1/history"))!.Length);
        var persisted = await admin.GetFromJsonAsync<JsonElement>($"{casePath}{statementId}");
        Assert.Equal("Resolved", persisted.GetProperty("rows")[0].GetProperty("case").GetProperty("status").GetString());
        Assert.Equal("AmountMismatch", persisted.GetProperty("rows")[0].GetProperty("status").GetString());
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM reconciliation.statement_cases WHERE status='Resolved'"));
        Assert.Equal(2L, await Check<long>("SELECT count(*) FROM reconciliation.statement_case_actions"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM reconciliation.statements WHERE confirmed_at_utc IS NOT NULL"));
        Assert.Equal(settleMerchant ? 11L : 8L, await Check<long>("SELECT count(*) FROM ledger.journals WHERE status='Posted'"));
    }
}
