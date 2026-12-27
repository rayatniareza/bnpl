using System.Globalization;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Credit.Contracts;
using RY.Ledger.Contracts;
using RY.Lending.Application;
using RY.Lending.Contracts;
using RY.Lending.Domain;
using RY.Payments.Contracts;
using RY.Notifications.Contracts;

namespace RY.Lending.Infrastructure;

internal sealed class Repayments(LendingDbContext db, IPaymentOperations payments, IHostEnvironment env,
    TimeProvider clock, IAuditWriter audit, INotificationPublisher notices) : IRepayments, ICreditRestorationVerification
{
    internal static RepaymentView View(Repayment row) => new(row.Id, row.LoanId, row.Amount.ToString(CultureInfo.InvariantCulture),
        row.Status, row.JournalId, row.CompletedAtUtc);
    internal Task Lock(Guid loan, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({"ry.repay:" + loan.ToString("N")},0))", ct);
    private static PaymentPurpose Purpose(Repayment row) => row.Mode switch
    {
        "Single" => PaymentPurpose.InstallmentRepayment,
        "Early" => PaymentPurpose.EarlySettlement,
        _ => PaymentPurpose.PartialRepayment
    };

    public async Task<RepaymentView> Start(Guid customer, Guid loanId, RepaymentInput input, string key, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || key is not { Length: > 0 and <= 120 } || key.Any(char.IsControl) ||
            input.Mode is not ("Single" or "Partial" or "Multiple" or "Early") ||
            !long.TryParse(input.AmountRial, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
            throw new LendingError("lending.invalid_repayment", 400);
        await Lock(loanId, ct);
        var loan = await db.Loans.Include(l => l.Parts).SingleOrDefaultAsync(l => l.Id == loanId && l.CustomerId == customer, ct)
            ?? throw new LendingError("lending.not_found", 404);
        if (await db.Set<Repayment>().SingleOrDefaultAsync(r => r.LoanId == loanId && r.Key == key, ct) is { } prior)
            return prior.Amount == amount && prior.Mode == input.Mode ? View(prior) : throw new LendingError("lending.replay_conflict");
        if (await db.Set<Repayment>().AnyAsync(r => r.LoanId == loanId && r.Status == "Pending", ct))
            throw new LendingError("lending.pending_repayment");
        var next = loan.Parts.Where(p => !p.Checkout && p.Remaining > 0).OrderBy(p => p.Number).FirstOrDefault();
        if (amount > loan.Outstanding || input.Mode == "Early" && amount != loan.Outstanding ||
            input.Mode == "Single" && amount != next?.Remaining) throw new LendingError("lending.invalid_amount", 400);
        var row = new Repayment { LoanId = loanId, Key = key, Amount = amount, Mode = input.Mode, CreatedAtUtc = clock.GetUtcNow() };
        var intent = await payments.InitiateAsync(new(Purpose(row), row.Id, customer, amount, $"repay:{row.Id:N}"), ct);
        row.IntentId = intent.Id;
        // The customer initiates a local simulated receipt. It is not applied until a fresh worker scope verifies it.
        await payments.SimulateAsync(intent.Id, Simulation.Success, ct);
        db.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Lending", "RepaymentRequested", "Repayment", row.Id);
        return View(row);
    }

    public async Task<RepaymentView[]> List(Guid customer, Guid loanId, CancellationToken ct) =>
        (await (from r in db.Set<Repayment>().AsNoTracking()
                join loan in db.Loans.AsNoTracking() on r.LoanId equals loan.Id
                where loan.Id == loanId && loan.CustomerId == customer
                orderby r.CreatedAtUtc descending, r.Id
                select r).Take(100).ToArrayAsync(ct)).Select(View).ToArray();

    public async Task<bool> VerifyAsync(RestoreCredit command, bool isDrawReversal, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || !Guid.TryParseExact(command.RestorationReference, "N", out var id)) return false;
        if (isDrawReversal)
            return await (from row in db.Set<PrincipalCorrection>()
                          join loan in db.Loans on row.LoanId equals loan.Id
                          where row.Id == id && row.Principal == command.PrincipalRial && loan.DrawId == command.DrawId &&
                              loan.CustomerId == command.CustomerId
                          select row.Id).AnyAsync(ct);
        var intent = await (from row in db.Set<Repayment>().AsNoTracking()
                            join loan in db.Loans.AsNoTracking() on row.LoanId equals loan.Id
                            where row.Id == id && row.Amount == command.PrincipalRial && row.Status == "Pending" &&
                                loan.DrawId == command.DrawId && loan.CustomerId == command.CustomerId
                            select row.IntentId).SingleOrDefaultAsync(ct);
        return intent != Guid.Empty && await payments.FindAsync(intent, ct) is { Status: PaymentStatus.Succeeded, EvidenceId: not null } proof &&
            proof.BusinessId == id && proof.PartyId == command.CustomerId && proof.AmountRial == command.PrincipalRial &&
            proof.Purpose is PaymentPurpose.InstallmentRepayment or PaymentPurpose.PartialRepayment or PaymentPurpose.EarlySettlement;
    }

    public Task<Guid[]> Scan(CancellationToken ct) => db.Set<Repayment>().Where(r => r.Status == "Pending")
        .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).Select(r => r.Id).ToArrayAsync(ct);

    public async Task Apply(Guid id, ICreditRestorationService credit, IFinancialPostingService ledger, ILedgerAccountQueryService accounts,
        IFinancialPartyResolver parties, CancellationToken ct)
    {
        if (!env.IsDevelopment()) throw new LendingError("lending.simulation_forbidden", 403);
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
            TransactionScopeAsyncFlowOption.Enabled);
        var loanId = await db.Set<Repayment>().AsNoTracking().Where(r => r.Id == id).Select(r => r.LoanId).SingleAsync(ct);
        await Lock(loanId, ct);
        var row = await db.Set<Repayment>().SingleAsync(r => r.Id == id, ct);
        if (row.Status != "Pending") { tx.Complete(); return; }
        var loan = await db.Loans.Include(x => x.Parts).SingleAsync(x => x.Id == loanId, ct);
        var reference = row.Id.ToString("N");
        var now = clock.GetUtcNow();
        db.AddRange(loan.Allocate(row.Id, row.Amount, false, now));
        await credit.RestoreAsync(new(loan.DrawId, loan.CustomerId, row.Amount, reference, $"principal:{reference}"), ct);
        await payments.ConsumeAsync(row.IntentId, Purpose(row), row.Id, loan.CustomerId, row.Amount, ct);
        var customer = await parties.ResolveAsync("Orders", "Customer", loan.CustomerId.ToString("N"), $"C-{loan.CustomerId:N}", ct);
        var clearing = await accounts.FindAsync("1120", ct) ?? throw new LendingError("lending.missing_account");
        var receivable = await accounts.FindAsync("1210", ct) ?? throw new LendingError("lending.missing_account");
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
        var result = await ledger.PostAsync(new("Lending", "PrincipalRepaid", reference, $"repayment:{reference}", date, "IRR",
            "Development principal repayment", [new(clearing.Id, "Debit", new(row.Amount)), new(receivable.Id, "Credit", new(row.Amount), customer.Id)]), ct);
        row.JournalId = result.JournalEntryId;
        row.Status = "Completed";
        row.CompletedAtUtc = now;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Lending", "RepaymentApplied", "Repayment", row.Id);
        await notices.PublishAsync(NoticeAudience.Customer, loan.CustomerId, NoticeKind.RepaymentReceived, row.Id, ct);
        tx.Complete();
    }
}
