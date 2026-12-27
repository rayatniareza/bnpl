using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Ledger.Contracts;
using RY.Payments.Application;
using RY.Payments.Contracts;
using RY.Payments.Domain;

namespace RY.Payments.Infrastructure;

internal sealed class PspDeposits(PaymentsDbContext db, IPaymentOperations payments, IFinancialPostingService ledger,
    ILedgerAccountQueryService accounts, IAuditWriter audit, IHostEnvironment env, TimeProvider clock) : IPspDeposits
{
    private static DepositView View(PspDeposit row) => new(row.ReceiptId, row.IntentId, row.JournalId);

    public async Task<DepositView?> Find(Guid receiptId, CancellationToken ct) =>
        await db.Set<PspDeposit>().AsNoTracking().SingleOrDefaultAsync(row => row.ReceiptId == receiptId, ct) is { } row
            ? View(row) : null;

    private async Task Lock(Guid receiptId, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null) throw new PaymentException("payment.simulation_forbidden");
        await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({"ry.psp-deposit:" + receiptId.ToString("N")},0))", ct);
    }

    public async Task<DepositView> Request(Guid receiptId, Guid actor, CancellationToken ct)
    {
        await Lock(receiptId, ct);
        if (actor == Guid.Empty) throw new PaymentException("payment.simulation_forbidden");
        if (await db.Set<PspDeposit>().FindAsync([receiptId], ct) is { } existing) return View(existing);
        var receipt = await payments.FindAsync(receiptId, ct);
        if (receipt is not { Status: PaymentStatus.Succeeded, EvidenceId: { } proof } ||
            receipt.Purpose is not (PaymentPurpose.PurchaseInitialPayment or PaymentPurpose.InstallmentRepayment or PaymentPurpose.PartialRepayment or PaymentPurpose.EarlySettlement) ||
            !await db.Set<Consumption>().AnyAsync(x => x.EvidenceId == proof, ct))
            throw new PaymentException("payment.deposit_not_eligible");
        var intent = await payments.InitiateAsync(new(PaymentPurpose.PspDeposit, receiptId, receipt.PartyId,
            receipt.AmountRial, $"deposit:{receiptId:N}"), ct);
        var row = new PspDeposit { ReceiptId = receiptId, IntentId = intent.Id, RequestedBy = actor, CreatedAtUtc = clock.GetUtcNow() };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Payments", "PspDepositRequested", "Payment", receiptId, actorId: actor);
        return View(row);
    }

    internal Task<Guid[]> Scan(CancellationToken ct) => db.Set<PspDeposit>().AsNoTracking().Where(x => x.JournalId == null)
        .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.ReceiptId).Take(100).Select(x => x.ReceiptId).ToArrayAsync(ct);

    internal async Task Process(Guid receiptId, CancellationToken ct)
    {
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
            TransactionScopeAsyncFlowOption.Enabled);
        await Lock(receiptId, ct);
        var row = await db.Set<PspDeposit>().SingleAsync(x => x.ReceiptId == receiptId, ct);
        if (row.JournalId is null)
        {
            var intent = await payments.FindAsync(row.IntentId, ct) ?? throw new PaymentException("payment.not_found");
            if (intent.Status == PaymentStatus.Pending)
            {
                // Commit bank-provider evidence before attempting any ledger posting.
                await payments.SimulateAsync(row.IntentId, Simulation.Success, ct);
            }
            else
            {
                await payments.ConsumeAsync(row.IntentId, PaymentPurpose.PspDeposit, receiptId, intent.PartyId, intent.AmountRial, ct);
                var bank = await accounts.FindAsync("1110", ct) ?? throw new PaymentException("payment.account_missing");
                var clearing = await accounts.FindAsync("1120", ct) ?? throw new PaymentException("payment.account_missing");
                var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
                row.JournalId = (await ledger.PostAsync(new("Payments", "PspDeposited", receiptId.ToString("N"), $"deposit:{receiptId:N}",
                    date, "IRR", "Verified development PSP deposit", [new(bank.Id, "Debit", new(intent.AmountRial)), new(clearing.Id, "Credit", new(intent.AmountRial))]), ct)).JournalEntryId;
                await db.SaveChangesAsync(ct);
                await audit.WriteAsync("Payments", "PspDepositPosted", "Payment", receiptId, actorId: row.RequestedBy);
            }
        }
        tx.Complete();
    }
}
