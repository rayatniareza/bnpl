using System.Globalization;
using System.Text.Json;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Ledger.Contracts;
using RY.Lending.Contracts;
using RY.Merchants.Contracts;
using RY.Notifications.Contracts;
using RY.Orders.Application;
using RY.Orders.Contracts;
using RY.Orders.Domain;
using RY.Payments.Contracts;
using RY.Settlement.Contracts;

namespace RY.Orders.Infrastructure;

internal sealed class Refunds(OrdersDbContext db, SalesDesk desk, IMerchantSales sales, ILoanBook loans, IMerchantPayables payables,
    IPaymentOperations payments, IFinancialPostingService ledger, ILedgerAccountQueryService accounts, IFinancialPartyResolver parties,
    IAuditWriter audit, IHostEnvironment env, TimeProvider clock, INotificationPublisher notices, IOperatingCashGuard cash) : IRefunds
{
    internal const string LateReceiptKey = "ry-system:late-receipt";
    private static string Text(long amount) => amount.ToString(CultureInfo.InvariantCulture);
    private static long Amount(string? value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0
        ? amount : throw new OrderError("refund.invalid", 400);
    private static RefundView View(Refund r) => new(r.Id, r.OrderId, Text(r.Gross), Text(r.Principal), Text(r.Cash), Text(r.Commission), r.Status, r.JournalId, r.CashJournalId);
    private static OperatorRefund OperatorView(Refund row) => new(View(row), row.Reason, row.CreatedAtUtc);

    public async Task<OperatorRefundPage> OperatorList(int page, Guid? orderId, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new OrderError("order.page", 400);
        var query = db.Set<Refund>().AsNoTracking();
        if (orderId.HasValue) query = query.Where(x => x.OrderId == orderId);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Skip((page - 1) * 50).Take(51).ToArrayAsync(ct);
        return new(rows.Take(50).Select(OperatorView).ToArray(), rows.Length > 50);
    }

    public async Task<OperatorRefundDetail?> OperatorDetail(Guid refundId, CancellationToken ct)
    {
        var row = await db.Set<Refund>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == refundId, ct);
        if (row is null) return null;
        var attempts = await db.Set<RefundCashAttempt>().AsNoTracking().Where(x => x.RefundId == refundId)
            .OrderByDescending(x => x.Attempt).Take(50).ToArrayAsync(ct);
        var canRetry = env.IsDevelopment() && row.Status == "CashFailed" && row.Cash > 0 && row.IntentId.HasValue &&
            attempts.Any(x => x.IntentId == row.IntentId && x.Status == "Failed");
        return new(OperatorView(row), attempts.Select(AttemptView).ToArray(), canRetry);
    }
    private static RefundCashAttemptView AttemptView(RefundCashAttempt a) => new(a.Attempt, a.IntentId, a.Simulation, a.Status, a.Reason, a.CreatedAtUtc, a.CompletedAtUtc);
    private Task<Purchase?> Lock(Guid id, CancellationToken ct) => db.Orders.FromSqlInterpolated(
        $"SELECT * FROM orders.purchases WHERE id={id} FOR UPDATE").SingleOrDefaultAsync(ct);

    public async Task<RefundView[]> List(Guid actor, Guid merchant, Guid id, Guid? terminal, CancellationToken ct)
    {
        var scope = await sales.ScopeAsync(actor, merchant, ct);
        if (scope is null || !await db.Orders.AnyAsync(x => x.Id == id && x.MerchantId == merchant &&
            (!terminal.HasValue || x.TerminalId == terminal) && (!scope.BranchId.HasValue || x.BranchId == scope.BranchId), ct))
            throw new OrderError("order.not_found", 404);
        var rows = await db.Set<Refund>().AsNoTracking().Where(r => r.OrderId == id)
            .OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id).Take(100).ToArrayAsync(ct);
        return rows.Select(View).ToArray();
    }

    public async Task<RefundOptions> Options(Guid actor, Guid merchant, Guid id, CancellationToken ct)
    {
        var scope = await sales.ScopeAsync(actor, merchant, ct);
        if (scope is null) throw new OrderError("order.not_found", 404);
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.MerchantId == merchant &&
            (!scope.BranchId.HasValue || x.BranchId == scope.BranchId), ct) ?? throw new OrderError("order.not_found", 404);
        var prior = await db.Set<Refund>().AsNoTracking().Where(x => x.OrderId == id)
            .Select(x => new { x.Gross, x.ItemsJson }).ToArrayAsync(ct);
        var remaining = Math.Max(0, order.GrossRial - prior.Sum(x => x.Gross));
        if (!env.IsDevelopment() || !scope.CanRefund || remaining == 0 || order.Status is not (Phase.Confirmed or Phase.PartiallyRefunded))
            return new(false, "0", []);
        if (prior.Any(x => x.ItemsJson is null)) return new(true, Text(remaining), []);
        var claimed = prior.SelectMany(x => JsonSerializer.Deserialize<RefundItemRequest[]>(x.ItemsJson!) ?? [])
            .GroupBy(x => x.ProductReference, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity), StringComparer.Ordinal);
        var lines = (JsonSerializer.Deserialize<SaleLine[]>(order.LinesJson) ?? [])
            .Select(x => new RefundableLine(x.ProductReference, x.Description, x.Quantity, claimed.GetValueOrDefault(x.ProductReference), Text(x.Total())))
            .Where(x => x.ClaimedQuantity < x.OriginalQuantity).ToArray();
        return new(true, Text(remaining), lines);
    }

    public async Task<RefundCashAttemptView[]> CashAttempts(Guid actor, Guid merchant, Guid orderId, Guid refundId, Guid? terminal, CancellationToken ct)
    {
        var scope = await sales.ScopeAsync(actor, merchant, ct);
        if (scope is null || !await db.Set<Refund>().AnyAsync(x => x.Id == refundId && x.OrderId == orderId, ct) ||
            !await db.Orders.AnyAsync(x => x.Id == orderId && x.MerchantId == merchant &&
                (!terminal.HasValue || x.TerminalId == terminal) && (!scope.BranchId.HasValue || x.BranchId == scope.BranchId), ct))
            throw new OrderError("refund.not_found", 404);
        return (await db.Set<RefundCashAttempt>().AsNoTracking().Where(x => x.RefundId == refundId)
            .OrderBy(x => x.Attempt).ToArrayAsync(ct)).Select(AttemptView).ToArray();
    }

    public async Task<RefundView> RetryCash(Guid actor, Guid refundId, string key, CashRetryInput input, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || actor == Guid.Empty || key is not { Length: > 0 and <= 120 } ||
            key.Any(char.IsControl) || key.StartsWith("ry-system:", StringComparison.Ordinal) || key is "initial" or "late-receipt" ||
            input.Reason is not { Length: > 0 and <= 500 } ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Simulation is not ("success" or "failure" or "unknown" or "delayed"))
            throw new OrderError("refund.retry_invalid", 400);
        var orderId = await db.Set<Refund>().AsNoTracking().Where(x => x.Id == refundId).Select(x => (Guid?)x.OrderId)
            .SingleOrDefaultAsync(ct) ?? throw new OrderError("refund.not_found", 404);
        var order = await Lock(orderId, ct) ?? throw new OrderError("order.not_found", 404);
        var row = await db.Set<Refund>().SingleAsync(x => x.Id == refundId, ct);
        var replay = await db.Set<RefundCashAttempt>().SingleOrDefaultAsync(x => x.RefundId == refundId && x.RequestKey == key, ct);
        if (replay is not null)
            return replay.Reason == input.Reason && replay.Simulation == input.Simulation ? View(row) : throw new OrderError("refund.retry_conflicting_key");
        if (row.Status != "CashFailed" || row.Cash <= 0 || row.IntentId is null)
            throw new OrderError("refund.retry_unavailable");
        var prior = await db.Set<RefundCashAttempt>().SingleOrDefaultAsync(x => x.RefundId == refundId && x.IntentId == row.IntentId, ct);
        if (prior is not { Status: "Failed" }) throw new OrderError("refund.retry_unverified_failure");
        var next = checked((await db.Set<RefundCashAttempt>().Where(x => x.RefundId == refundId).Select(x => (int?)x.Attempt)
            .MaxAsync(ct) ?? 0) + 1);
        var attemptId = Guid.NewGuid();
        var intent = await payments.InitiateAsync(new(PaymentPurpose.CustomerRefund, attemptId, order.CustomerId!.Value,
            row.Cash, $"refund-cash:{row.Id:N}:{next}"), ct);
        db.Add(new RefundCashAttempt { Id = attemptId, RefundId = row.Id, Attempt = next, RequestKey = key, IntentId = intent.Id,
            Simulation = input.Simulation, Reason = input.Reason, Status = "Pending", CreatedAtUtc = clock.GetUtcNow() });
        row.IntentId = intent.Id;
        row.Status = "CashPending";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", "RefundCashRetryRequested", "Refund", row.Id, actorId: actor, reasonCode: "operator_retry");
        return View(row);
    }

    public async Task<RefundView> Request(Guid actor, Guid merchant, Guid id, string key, RefundInput input, Guid? terminal, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null) throw new OrderError("refund.forbidden", 403);
        var order = await Lock(id, ct);
        var scope = await sales.ScopeAsync(actor, merchant, ct);
        if (order is null || order.MerchantId != merchant || terminal is { } t && t != order.TerminalId ||
            scope is not { CanRefund: true } || scope.BranchId is { } branch && branch != order.BranchId)
            throw new OrderError("order.not_found", 404);
        if (key is not { Length: > 0 and <= 120 } || key.Any(char.IsControl) || key.StartsWith("ry-system:", StringComparison.Ordinal) || input.Reason is not { Length: > 0 and <= 500 } ||
            string.IsNullOrWhiteSpace(input.Reason) ||
            input.Simulation is not ("success" or "failure" or "unknown" or "delayed")) throw new OrderError("refund.invalid", 400);
        var itemsJson = ItemJson(input.Items);
        if (await db.Set<Refund>().SingleOrDefaultAsync(x => x.OrderId == id && x.Key == key, ct) is { } prior)
        {
            var sameAmount = input.Items is null && long.TryParse(input.AmountRial, NumberStyles.None, CultureInfo.InvariantCulture, out var supplied) && prior.Gross == supplied;
            var sameItemAmount = input.Items is not null && (input.AmountRial is null ||
                long.TryParse(input.AmountRial, NumberStyles.None, CultureInfo.InvariantCulture, out var itemAmount) && prior.Gross == itemAmount);
            return prior.Reason == input.Reason && prior.Simulation == input.Simulation &&
                (input.Items is null ? sameAmount && prior.ItemsJson is null : sameItemAmount && prior.ItemsJson == itemsJson)
                ? View(prior) : throw new OrderError("refund.conflicting_key");
        }
        var amount = input.Items is null ? Amount(input.AmountRial) : await ItemRefundAmount(order, itemsJson!, input.AmountRial, ct);
        var total = await db.Set<Refund>().Where(x => x.OrderId == id).SumAsync(x => x.Gross, ct);
        if (order.Status is not (Phase.Confirmed or Phase.PartiallyRefunded) || amount > order.GrossRial - total)
            throw new OrderError("refund.not_refundable");
        var row = new Refund { OrderId = id, ActorId = actor, Key = key, Reason = input.Reason, Gross = amount,
            Simulation = input.Simulation, ItemsJson = itemsJson, CreatedAtUtc = clock.GetUtcNow() };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", "RefundRequested", "Refund", row.Id, actorId: actor);
        return View(row);
    }

    private static string? ItemJson(RefundItemRequest[]? items)
    {
        if (items is null) return null;
        if (items.Length is < 1 or > 200 || items.Any(x => x is null || string.IsNullOrWhiteSpace(x.ProductReference) ||
                x.ProductReference.Length > 100 || x.ProductReference.Any(char.IsControl) || x.Quantity <= 0) ||
            items.Select(x => x.ProductReference).Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new OrderError("refund.invalid_items", 400);
        return JsonSerializer.Serialize(items.OrderBy(x => x.ProductReference, StringComparer.Ordinal));
    }

    private async Task<long> ItemRefundAmount(Purchase order, string itemsJson, string? suppliedAmount, CancellationToken ct)
    {
        var claims = JsonSerializer.Deserialize<RefundItemRequest[]>(itemsJson) ?? throw new OrderError("refund.invalid_items", 400);
        var prior = await db.Set<Refund>().Where(x => x.OrderId == order.Id).ToArrayAsync(ct);
        // Amount-only claims cannot be allocated back to item quantities. Refuse mixed modes rather than risk a duplicate item refund.
        if (prior.Any(x => x.ItemsJson is null)) throw new OrderError("refund.mixed_item_and_amount_claims");
        var lines = JsonSerializer.Deserialize<SaleLine[]>(order.LinesJson) ?? [];
        var oldClaims = prior.SelectMany(x => JsonSerializer.Deserialize<RefundItemRequest[]>(x.ItemsJson!) ?? [])
            .GroupBy(x => x.ProductReference, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity), StringComparer.Ordinal);
        long amount = 0;
        try
        {
            foreach (var claim in claims)
            {
                var matching = lines.Where(x => x.ProductReference == claim.ProductReference).ToArray();
                if (matching.Length != 1) throw new OrderError("refund.item_not_found", 400);
                var line = matching[0];
                var already = oldClaims.GetValueOrDefault(claim.ProductReference);
                var next = checked(already + claim.Quantity);
                if (next > line.Quantity) throw new OrderError("refund.item_quantity_exceeded");
                long Allocated(int quantity) => (long)((Int128)line.Total() * quantity / line.Quantity);
                amount = checked(amount + Allocated(next) - Allocated(already));
            }
        }
        catch (OverflowException) { throw new OrderError("refund.amount_overflow", 400); }
        if (amount <= 0 || suppliedAmount is not null && Amount(suppliedAmount) != amount)
            throw new OrderError("refund.item_amount_mismatch", 400);
        return amount;
    }

    public async Task<RefundView[]> LateReceipts(CancellationToken ct)
    {
        var rows = await db.Set<Refund>().AsNoTracking().Where(x => x.Key == LateReceiptKey)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).ToArrayAsync(ct);
        return rows.Select(View).ToArray();
    }

    public async Task<RefundView> AuthorizeLateRefund(Guid actor, Guid id, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || actor == Guid.Empty)
            throw new OrderError("refund.forbidden", 403);
        var orderId = await db.Set<Refund>().AsNoTracking().Where(x => x.Id == id && x.Key == LateReceiptKey)
            .Select(x => (Guid?)x.OrderId).SingleOrDefaultAsync(ct) ?? throw new OrderError("refund.not_found", 404);
        var order = await Lock(orderId, ct) ?? throw new OrderError("order.not_found", 404);
        var row = await db.Set<Refund>().SingleAsync(x => x.Id == id, ct);
        if (row.Status is "CashPending" or "Completed") return View(row);
        if (order.Status != Phase.LatePaymentRefundDue || row.Status != "CashApproval" ||
            row.JournalId is null || row.Cash <= 0 || row.Cash != order.ImmediateRial || order.CustomerId is not { } customer)
            throw new OrderError("refund.recovery_unavailable");
        var attemptId = Guid.NewGuid();
        var intent = await payments.InitiateAsync(new(PaymentPurpose.CustomerRefund, attemptId, customer, row.Cash,
            $"refund-cash:{row.Id:N}"), ct);
        db.Add(new RefundCashAttempt { Id = attemptId, RefundId = row.Id, Attempt = 1, RequestKey = "late-receipt", IntentId = intent.Id,
            Simulation = "success", Reason = "Authorized late-receipt recovery", Status = "Pending", CreatedAtUtc = clock.GetUtcNow() });
        row.IntentId = intent.Id;
        row.Status = "CashPending";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", "LateReceiptRefundAuthorized", "Refund", id, actorId: actor);
        return View(row);
    }

    internal Task<Guid[]> Scan(CancellationToken ct) => db.Set<Refund>().Where(x => x.Status == "Requested" || x.Status == "CashPending")
        .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).Select(x => x.Id).ToArrayAsync(ct);

    internal async Task Process(Guid id, CancellationToken ct)
    {
        if (!env.IsDevelopment()) throw new OrderError("refund.forbidden", 403);
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
            TransactionScopeAsyncFlowOption.Enabled);
        var orderId = await db.Set<Refund>().AsNoTracking().Where(x => x.Id == id).Select(x => x.OrderId).SingleAsync(ct);
        var order = await Lock(orderId, ct) ?? throw new OrderError("order.not_found", 404);
        var row = await db.Set<Refund>().SingleAsync(x => x.Id == id, ct);
        if (row.Status == "Requested") await Adjust(order, row, ct);
        else if (row.Status == "CashPending") await Clear(order, row, ct);
        tx.Complete();
    }

    private async Task<PostingLine> Line(string code, string side, long amount, Guid? party, CancellationToken ct) =>
        new((await accounts.FindAsync(code, ct) ?? throw new OrderError("refund.account_missing")).Id, side, new(amount), party);

    private Task<PartyView> Customer(Purchase order, CancellationToken ct) => parties.ResolveAsync("Orders", "Customer",
        order.CustomerId!.Value.ToString("N"), $"C-{order.CustomerId:N}", ct);

    private async Task Adjust(Purchase order, Refund row, CancellationToken ct)
    {
        var prior = await db.Set<Refund>().Where(x => x.OrderId == order.Id && x.JournalId != null).SumAsync(x => x.Gross, ct);
        var total = checked(prior + row.Gross);
        if (total > order.GrossRial) throw new OrderError("refund.over_amount");
        long Fee(long gross) => (long)((Int128)gross * order.CommissionRial / order.GrossRial);
        row.Commission = Fee(total) - Fee(prior);
        row.Principal = await loans.ReduceForRefundAsync(order.ContractId!.Value, row.Id, row.Gross, ct);
        row.Cash = row.Gross - row.Principal;
        var merchantEffect = await payables.AdjustForRefundAsync(order.Id, row.Gross - row.Commission, ct);
        // Produce the simulator intent before taking the Ledger lock; no provider result is assumed here.
        if (row.Cash > 0)
        {
            var attemptId = Guid.NewGuid();
            var intent = await payments.InitiateAsync(new(PaymentPurpose.CustomerRefund, attemptId, order.CustomerId!.Value, row.Cash,
                $"refund-cash:{row.Id:N}:1"), ct);
            row.IntentId = intent.Id;
            db.Add(new RefundCashAttempt { Id = attemptId, RefundId = row.Id, Attempt = 1, RequestKey = "initial", IntentId = intent.Id,
                Simulation = row.Simulation, Reason = "Initial refund disbursement", Status = "Pending", CreatedAtUtc = clock.GetUtcNow() });
        }
        var buyer = await Customer(order, ct);
        var merchant = await parties.ResolveAsync("Orders", "Merchant", order.MerchantId.ToString("N"), $"M-{order.MerchantId:N}", ct);
        var lines = new List<PostingLine>();
        if (merchantEffect.PayableReduction > 0) lines.Add(await Line("2110", "Debit", merchantEffect.PayableReduction, merchant.Id, ct));
        if (merchantEffect.MerchantReceivable > 0) lines.Add(await Line("1220", "Debit", merchantEffect.MerchantReceivable, merchant.Id, ct));
        if (row.Commission > 0) lines.Add(await Line("2220", "Debit", row.Commission, null, ct));
        if (row.Principal > 0) lines.Add(await Line("1210", "Credit", row.Principal, buyer.Id, ct));
        if (row.Cash > 0) lines.Add(await Line("2120", "Credit", row.Cash, buyer.Id, ct));
        row.JournalId = (await ledger.PostAsync(new("Orders", "RefundAdjustment", row.Id.ToString("N"), $"refund:{row.Id:N}",
            SalesDesk.BusinessDate(clock.GetUtcNow()), "IRR", "Development refund adjustment", lines), ct)).JournalEntryId;
        row.Status = row.Cash == 0 ? "Completed" : "CashPending";
        order.Transition(total == order.GrossRial ? Phase.Refunded : Phase.PartiallyRefunded);
        await desk.Record(order, row.ActorId, row.Cash == 0 ? "RefundCompleted" : "RefundAdjusted", ct);
        if (row.Cash == 0) await notices.PublishAsync(NoticeAudience.Customer, order.CustomerId!.Value, NoticeKind.RefundCompleted, row.Id, ct);
    }

    private async Task Clear(Purchase order, Refund row, CancellationToken ct)
    {
        var intent = row.IntentId!.Value;
        var attempt = await db.Set<RefundCashAttempt>().SingleOrDefaultAsync(x => x.RefundId == row.Id && x.IntentId == intent, ct)
            ?? throw new OrderError("refund.attempt_missing");
        var prior = await payments.FindAsync(intent, ct) ?? throw new OrderError("refund.intent_missing");
        var holdReference = intent.ToString("N");
        var hold = await cash.FindAsync("Orders", holdReference, ct);
        // Existing installations used the refund ID as their hold reference. Preserve and consume that active hold after the additive migration.
        if (hold is null && row.Id != attempt.Id)
        {
            var legacyReference = row.Id.ToString("N");
            var legacyHold = await cash.FindAsync("Orders", legacyReference, ct);
            if (legacyHold is { State: "Active" }) (holdReference, hold) = (legacyReference, legacyHold);
        }
        if (prior.Status != PaymentStatus.Succeeded)
        {
            if (hold is null)
            {
                if (!await cash.HoldAsync("Orders", holdReference, row.Cash, ct)) return;
            }
            else if (hold.State != "Active" || hold.AmountRial != Text(row.Cash)) throw new OrderError("refund.cash_hold_conflict");
            var mode = attempt.Simulation switch { "failure" => Simulation.Failure, "unknown" => Simulation.Unknown,
                "delayed" => Simulation.DelayedSuccess, _ => Simulation.Success };
            var result = prior.Status == PaymentStatus.Pending ? await payments.SimulateAsync(intent, mode, ct) : await payments.InquireAsync(intent, ct);
            if (result.Status is PaymentStatus.Failed or PaymentStatus.Cancelled)
            {
                await cash.ReleaseAsync("Orders", holdReference, ct);
                row.Status = "CashFailed";
                attempt.Status = "Failed";
                attempt.CompletedAtUtc = clock.GetUtcNow();
                await db.SaveChangesAsync(ct);
                await audit.WriteAsync("Orders", "RefundPaymentFailed", "Refund", row.Id);
            }
            else if (result.Status == PaymentStatus.Succeeded) attempt.Status = "Succeeded";
            else if (result.Status == PaymentStatus.PendingResolution) attempt.Status = "Unknown";
            else attempt.Status = "Pending";
            if (result.Status is PaymentStatus.Succeeded or PaymentStatus.PendingResolution)
                await db.SaveChangesAsync(ct);
            // Commit provider evidence in its own transaction before applying it.
            return;
        }
        if (hold is null)
        {
            if (!await cash.HoldAsync("Orders", holdReference, row.Cash, ct)) return;
        }
        else if (hold.State != "Active" || hold.AmountRial != Text(row.Cash)) throw new OrderError("refund.cash_hold_conflict");
        await payments.ConsumeAsync(intent, PaymentPurpose.CustomerRefund, attempt.Id, order.CustomerId!.Value, row.Cash, ct);
        var buyer = await Customer(order, ct);
        var lines = new[] { await Line("2120", "Debit", row.Cash, buyer.Id, ct), await Line("1110", "Credit", row.Cash, null, ct) };
        row.CashJournalId = (await ledger.PostAsync(new("Orders", "RefundPaid", intent.ToString("N"), $"refund-paid:{row.Id:N}:{attempt.Attempt}",
            SalesDesk.BusinessDate(clock.GetUtcNow()), "IRR", "Development customer refund", lines), ct)).JournalEntryId;
        row.Status = "Completed";
        attempt.Status = "Applied";
        attempt.CompletedAtUtc = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", "RefundCompleted", "Refund", row.Id);
        await notices.PublishAsync(NoticeAudience.Customer, order.CustomerId!.Value, NoticeKind.RefundCompleted, row.Id, ct);
    }
}
