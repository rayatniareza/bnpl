using System.Globalization;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Ledger.Contracts;
using RY.Merchants.Contracts;
using RY.Notifications.Contracts;
using RY.Payments.Contracts;
using RY.Settlement.Application;
using RY.Settlement.Contracts;
using RY.Settlement.Domain;

namespace RY.Settlement.Infrastructure;

internal sealed class Payouts(SettlementDbContext db, IMerchantQueries merchants, IMerchantPayoutDestination destinations,
    IPaymentOperations payments, IOperatingCashGuard cash, IFinancialPostingService ledger, IFinancialPartyResolver parties,
    ILedgerAccountQueryService accounts, IFinancialPeriodQueryService periods, IAuditWriter audit, IHostEnvironment env, TimeProvider clock,
    INotificationPublisher notices) : IPayouts
{
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
    private static PayoutView View(PayoutBatch b) => new(b.Id, b.MerchantId, b.AmountRial.ToString(CultureInfo.InvariantCulture),
        b.Status, b.MakerId, b.ApproverId, b.JournalId, b.Items.Select(x => x.OrderId).ToArray(), b.CreatedAtUtc);
    private void RequireTransaction()
    {
        if (!env.IsDevelopment() || Transaction.Current is null) throw new SettlementError("settlement.transaction_required", 403);
    }

    public async Task<PayoutView> Prepare(Guid actor, PayoutInput input, string key, CancellationToken ct)
    {
        RequireTransaction();
        if (actor == Guid.Empty || input.MerchantId == Guid.Empty || key is not { Length: > 0 and <= 120 } || key.Any(char.IsControl) ||
            input.Simulation is not ("success" or "failure" or "unknown" or "timeout" or "delayed")) throw new SettlementError("settlement.invalid_batch", 400);
        await merchants.LockForCreditEligibilityAsync(input.MerchantId, ct);
        if (await db.Set<PayoutBatch>().Include(x => x.Items).SingleOrDefaultAsync(x => x.MerchantId == input.MerchantId && x.Key == key, ct) is { } existing)
            return existing.MakerId == actor && existing.Simulation == input.Simulation ? View(existing) : throw new SettlementError("settlement.conflicting_key");
        var date = Today;
        var destination = await destinations.ApprovedAsync(input.MerchantId, date, ct) ?? throw new SettlementError("settlement.destination_unapproved");
        var selected = await db.Payables.FromSqlInterpolated($"""
            SELECT * FROM settlement.payables WHERE merchant_id={input.MerchantId} AND eligible_on<={date}
                AND NOT held AND net-adjusted-paid>0 AND (historical_account_id IS NULL OR historical_account_id={destination.AccountId})
            ORDER BY order_id LIMIT 500 FOR UPDATE
            """).ToArrayAsync(ct);
        var amount = selected.Sum(x => x.Remaining);
        if (amount <= 0 || amount < selected.Max(x => x.Threshold)) throw new SettlementError("settlement.below_threshold");
        var batch = new PayoutBatch { MerchantId = input.MerchantId, MakerId = actor, AmountRial = amount,
            BankAccountId = destination.AccountId, BankAccountVersion = destination.Version, Key = key,
            Simulation = input.Simulation, CreatedAtUtc = clock.GetUtcNow() };
        foreach (var row in selected)
        {
            batch.Items.Add(new(batch.Id, row.OrderId, row.Remaining));
            row.Claim(batch.Id);
        }
        db.Add(batch);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Settlement", "PayoutPrepared", "PayoutBatch", batch.Id, actorId: actor);
        return View(batch);
    }

    private async Task<PayoutBatch> Lock(Guid id, CancellationToken ct)
    {
        var batch = await db.Set<PayoutBatch>().FromSqlInterpolated($"SELECT * FROM settlement.payout_batches WHERE id={id} FOR UPDATE")
            .SingleOrDefaultAsync(ct) ?? throw new SettlementError("settlement.not_found", 404);
        await db.Entry(batch).Collection(x => x.Items).LoadAsync(ct);
        return batch;
    }

    public async Task<PayoutView> Approve(Guid actor, Guid id, CancellationToken ct)
    {
        RequireTransaction();
        var batch = await Lock(id, ct);
        if (actor == Guid.Empty || actor == batch.MakerId) throw new SettlementError("settlement.separation_of_duties", 403);
        if (batch.ApproverId == actor) return View(batch);
        if (batch.Status != "PendingApproval") throw new SettlementError("settlement.invalid_status");
        await merchants.LockForCreditEligibilityAsync(batch.MerchantId, ct);
        if (!await DestinationUnchanged(batch, Today, ct)) throw new SettlementError("settlement.destination_changed");
        var intent = await payments.InitiateAsync(new(PaymentPurpose.MerchantPayout, batch.Id, batch.MerchantId,
            batch.AmountRial, $"payout:{batch.Id:N}"), ct);
        batch.IntentId = intent.Id;
        batch.ApproverId = actor;
        batch.Status = "Approved";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Settlement", "PayoutApproved", "PayoutBatch", id, actorId: actor);
        return View(batch);
    }

    private async Task<bool> DestinationUnchanged(PayoutBatch batch, DateOnly date, CancellationToken ct) =>
        await destinations.ApprovedAsync(batch.MerchantId, date, ct) is { } destination &&
        destination.AccountId == batch.BankAccountId && destination.Version == batch.BankAccountVersion;

    public async Task<PayoutView[]> List(CancellationToken ct) => (await db.Set<PayoutBatch>().AsNoTracking()
        .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).Include(x => x.Items).ToArrayAsync(ct)).Select(View).ToArray();

    public async Task<PayoutDetail?> Detail(Guid id, CancellationToken ct)
    {
        var batch = await db.Set<PayoutBatch>().AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return null;
        var payment = batch.IntentId is { } intent ? await payments.FindAsync(intent, ct) : null;
        if (payment is null || payment.Purpose != PaymentPurpose.MerchantPayout || payment.BusinessId != id ||
            payment.PartyId != batch.MerchantId || payment.AmountRial != batch.AmountRial)
            return new(View(batch), null, null, false);
        return new(View(batch), batch.IntentId, payment.Status.ToString(),
            payment.Status == PaymentStatus.Succeeded && payment.EvidenceId.HasValue);
    }

    internal Task<Guid[]> Scan(CancellationToken ct) => db.Set<PayoutBatch>().AsNoTracking()
        .Where(x => x.Status == "Approved" || x.Status == "PendingResolution" || x.Status == "Processing")
        .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).Select(x => x.Id).ToArrayAsync(ct);

    internal async Task Process(Guid id, CancellationToken ct)
    {
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
            TransactionScopeAsyncFlowOption.Enabled);
        RequireTransaction();
        var batch = await Lock(id, ct);
        if (batch.Status is "Approved" or "Processing" or "PendingResolution") await Advance(batch, ct);
        tx.Complete();
    }

    private async Task Advance(PayoutBatch batch, CancellationToken ct)
    {
        var id = batch.IntentId!.Value;
        var date = Today;
        var payment = await payments.FindAsync(id, ct) ?? throw new SettlementError("settlement.intent_missing");
        if (payment.Status == PaymentStatus.Pending)
        {
            await merchants.LockForCreditEligibilityAsync(batch.MerchantId, ct);
            if (!await DestinationUnchanged(batch, date, ct))
            {
                await Finish(batch, false, "DestinationChanged", ct);
                return;
            }
            if (await periods.FindAsync(date, ct) is not { Status: "Open" } ||
                !await cash.HoldAsync("Settlement", batch.Id.ToString("N"), batch.AmountRial, ct)) return;
            var mode = batch.Simulation switch { "failure" => Simulation.Failure, "unknown" => Simulation.Unknown, "timeout" => Simulation.Timeout,
                "delayed" => Simulation.DelayedSuccess, _ => Simulation.Success };
            payment = await payments.SimulateAsync(id, mode, ct);
            await RecordOutcome(batch, payment, ct);
            return; // Durable outcome is committed before posting.
        }
        if (payment.Status == PaymentStatus.PendingResolution)
        {
            payment = await payments.InquireAsync(id, ct);
            if (payment.Status != PaymentStatus.PendingResolution) await RecordOutcome(batch, payment, ct);
            return;
        }
        if (payment.Status != PaymentStatus.Succeeded)
        {
            await cash.ReleaseAsync("Settlement", batch.Id.ToString("N"), ct);
            await Finish(batch, false, "Failed", ct);
            return;
        }
        // A confirmed provider outcome is applied to its original claim, even if the primary account changed later.
        var rows = await Items(batch, ct);
        await payments.ConsumeAsync(id, PaymentPurpose.MerchantPayout, batch.Id, batch.MerchantId, batch.AmountRial, ct);
        var merchantParty = await parties.ResolveAsync("Orders", "Merchant", batch.MerchantId.ToString("N"), $"M-{batch.MerchantId:N}", ct);
        var payable = await accounts.FindAsync("2110", ct) ?? throw new SettlementError("settlement.missing_account");
        var bank = await accounts.FindAsync("1110", ct) ?? throw new SettlementError("settlement.missing_account");
        batch.JournalId = (await ledger.PostAsync(new("Settlement", "MerchantPaid", batch.Id.ToString("N"), $"settle:{batch.Id:N}",
            date, "IRR", "Development merchant payout", [new(payable.Id, "Debit", new(batch.AmountRial), merchantParty.Id), new(bank.Id, "Credit", new(batch.AmountRial))]), ct)).JournalEntryId;
        await Finish(batch, true, "Completed", ct, rows);
    }

    private async Task RecordOutcome(PayoutBatch batch, PaymentResult result, CancellationToken ct)
    {
        batch.Status = result.Status == PaymentStatus.PendingResolution ? "PendingResolution" : "Processing";
        await db.SaveChangesAsync(ct);
    }

    private async Task<Payable[]> Items(PayoutBatch batch, CancellationToken ct)
    {
        var ids = batch.Items.Select(x => x.OrderId).ToArray();
        var rows = await db.Payables.FromSqlInterpolated($"SELECT * FROM settlement.payables WHERE order_id = ANY({ids}) ORDER BY order_id FOR UPDATE")
            .ToArrayAsync(ct);
        if (rows.Length != ids.Length || rows.Any(row => !row.Held || row.BatchId != batch.Id || row.Remaining != batch.Items.Single(x => x.OrderId == row.OrderId).AmountRial))
            throw new SettlementError("settlement.invalid_claim");
        return rows;
    }

    private async Task Finish(PayoutBatch batch, bool paid, string status, CancellationToken ct, Payable[]? locked = null)
    {
        foreach (var row in locked ?? await Items(batch, ct)) row.Finish(batch.Id, paid ? row.Remaining : 0);
        batch.Status = status;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Settlement", paid ? "PayoutPosted" : "PayoutStopped", "PayoutBatch", batch.Id, reasonCode: status);
        if (paid) await notices.PublishAsync(NoticeAudience.Merchant, batch.MerchantId, NoticeKind.SettlementCompleted, batch.Id, ct);
    }
}
