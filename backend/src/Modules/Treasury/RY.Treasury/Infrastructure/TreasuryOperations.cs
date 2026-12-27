using System.Globalization;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Ledger.Contracts;
using RY.Payments.Contracts;
using RY.Treasury.Application;
using RY.Treasury.Contracts;
using RY.Treasury.Domain;

namespace RY.Treasury.Infrastructure;

internal sealed class TreasuryOperations(TreasuryDbContext db, IPaymentOperations payments, IFinancialPostingService ledger,
    ILedgerAccountQueryService accounts, IFinancialPartyResolver parties, IOperatingCashGuard cash, IFinancialPeriodQueryService periods,
    IAuditWriter audit, IHostEnvironment env, IConfiguration config, TimeProvider clock) : ITreasuryOperations, IPurchaseFunding, IFundingControlQuery
{
    public Task<decimal> ExternalOutstandingAsync(CancellationToken ct) => db.Set<FundingSource>().Where(x => x.Type != "InternalCapital")
        .SumAsync(x => (decimal)x.Received - x.Repaid, ct);

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
    private static string Text(long amount) => amount.ToString(CultureInfo.InvariantCulture);
    private static long Amount(string value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0
        ? amount : throw new TreasuryError("treasury.invalid_amount", 400);
    private static SourceView View(FundingSource s) => new(s.Id, s.Code, s.Name, s.Type, Text(s.Ceiling), Text(s.Received), Text(s.Repaid), Text(s.Allocated), Text(s.Available));
    private static TransferView View(FundingTransfer t) => new(t.Id, t.SourceId, t.MakerId, t.ApproverId, Text(t.Amount), t.Repayment, t.Status, t.JournalId);
    private static PaymentPurpose Purpose(FundingTransfer t) => t.Repayment ? PaymentPurpose.FundingRepayment : PaymentPurpose.FundingReceipt;
    private void RequireTransaction()
    {
        if (!env.IsDevelopment() || Transaction.Current is null) throw new TreasuryError("treasury.transaction_required", 403);
    }

    public async Task<SourceView[]> Sources(CancellationToken ct) => (await db.Set<FundingSource>().AsNoTracking().OrderBy(x => x.Code).Take(100).ToArrayAsync(ct)).Select(View).ToArray();
    public async Task<TransferView[]> Transfers(CancellationToken ct) => (await db.Set<FundingTransfer>().AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).ToArrayAsync(ct)).Select(View).ToArray();

    public async Task<SourceView> Define(Guid actor, SourceInput input, CancellationToken ct)
    {
        RequireTransaction();
        if (actor == Guid.Empty || input.Code is not { Length: > 0 and <= 32 } || !input.Code.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ||
            input.Name is not { Length: > 0 and <= 120 } || string.IsNullOrWhiteSpace(input.Name) || input.AgreementReference is not { Length: > 0 and <= 100 } ||
            input.Type is not ("InternalCapital" or "ExternalBank" or "ExternalInvestor" or "OtherApprovedPartner") || input.EffectiveTo <= input.EffectiveFrom ||
            input.AnnualCostBasisPoints is < 0 or > 10000) throw new TreasuryError("treasury.invalid_source", 400);
        var source = new FundingSource { Code = input.Code.ToUpperInvariant(), Name = input.Name, Type = input.Type, AgreementReference = input.AgreementReference,
            EffectiveFrom = input.EffectiveFrom, EffectiveTo = input.EffectiveTo, Ceiling = Amount(input.CeilingRial), AnnualCostBasisPoints = input.AnnualCostBasisPoints };
        db.Add(source);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Treasury", "SourceDefined", "FundingSource", source.Id, actorId: actor);
        return View(source);
    }

    private async Task<FundingSource> Source(Guid id, CancellationToken ct) => await db.Set<FundingSource>()
        .FromSqlInterpolated($"SELECT * FROM treasury.funding_sources WHERE id={id} FOR UPDATE").SingleOrDefaultAsync(ct)
        ?? throw new TreasuryError("treasury.source_missing", 404);

    private bool WithinLimit(FundingSource source, long amount, bool repayment) => repayment
        ? !source.IsInternal && amount <= source.Available
        : Today >= source.EffectiveFrom && Today < source.EffectiveTo && amount <= source.Ceiling - source.Received;

    public async Task<TransferView> Request(Guid actor, TransferInput input, string key, CancellationToken ct)
    {
        RequireTransaction();
        var amount = Amount(input.AmountRial);
        if (actor == Guid.Empty || key is not { Length: > 0 and <= 120 } || key.Any(char.IsControl)) throw new TreasuryError("treasury.invalid_request", 400);
        var source = await Source(input.SourceId, ct);
        if (await db.Set<FundingTransfer>().SingleOrDefaultAsync(x => x.SourceId == source.Id && x.Key == key, ct) is { } prior)
            return prior.Amount == amount && prior.MakerId == actor && prior.Repayment == input.Repayment ? View(prior) : throw new TreasuryError("treasury.conflicting_key");
        if (!WithinLimit(source, amount, input.Repayment) || await db.Set<FundingTransfer>().AnyAsync(x => x.SourceId == source.Id &&
            (x.Status == "PendingApproval" || x.Status == "Approved" || x.Status == "Processing"), ct)) throw new TreasuryError("treasury.transfer_unavailable");
        var row = new FundingTransfer { SourceId = source.Id, MakerId = actor, Key = key, Amount = amount, Repayment = input.Repayment,
            Status = "PendingApproval", CreatedAtUtc = clock.GetUtcNow() };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Treasury", "TransferRequested", "FundingTransfer", row.Id, actorId: actor);
        return View(row);
    }

    private async Task<FundingTransfer> Transfer(Guid id, CancellationToken ct) => await db.Set<FundingTransfer>()
        .FromSqlInterpolated($"SELECT * FROM treasury.funding_transfers WHERE id={id} FOR UPDATE").SingleOrDefaultAsync(ct)
        ?? throw new TreasuryError("treasury.transfer_missing", 404);

    public async Task<TransferView> Approve(Guid actor, Guid id, CancellationToken ct)
    {
        RequireTransaction();
        var row = await Transfer(id, ct);
        if (actor == Guid.Empty || actor == row.MakerId) throw new TreasuryError("treasury.separation_of_duties", 403);
        if (row.ApproverId == actor) return View(row);
        var source = await Source(row.SourceId, ct);
        if (row.Status != "PendingApproval" || !WithinLimit(source, row.Amount, row.Repayment)) throw new TreasuryError("treasury.transfer_unavailable");
        var intent = await payments.InitiateAsync(new(Purpose(row), row.Id, source.Id, row.Amount, $"funding:{row.Id:N}"), ct);
        row.ApproverId = actor;
        row.IntentId = intent.Id;
        row.Status = "Approved";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Treasury", "TransferApproved", "FundingTransfer", id, actorId: actor);
        return View(row);
    }

    internal Task<Guid[]> Scan(CancellationToken ct) => db.Set<FundingTransfer>().Where(x => x.Status == "Approved" || x.Status == "Processing")
        .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => x.Id).Take(100).ToArrayAsync(ct);

    internal async Task Process(Guid id, CancellationToken ct)
    {
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) }, TransactionScopeAsyncFlowOption.Enabled);
        RequireTransaction();
        var row = await Transfer(id, ct);
        if (row.Status is "Approved" or "Processing") await Advance(row, ct);
        tx.Complete();
    }

    private async Task Advance(FundingTransfer row, CancellationToken ct)
    {
        var source = await Source(row.SourceId, ct);
        var intent = row.IntentId!.Value;
        if (!WithinLimit(source, row.Amount, row.Repayment)) throw new TreasuryError("treasury.transfer_unavailable");
        var date = Today;
        if (row.Status == "Approved")
        {
            if (await periods.FindAsync(date, ct) is not { Status: "Open" } ||
                row.Repayment && !await cash.HoldAsync("Treasury", row.Id.ToString("N"), row.Amount, ct)) return;
            await payments.SimulateAsync(intent, Simulation.Success, ct);
            row.Status = "Processing";
            await db.SaveChangesAsync(ct);
            return;
        }
        await payments.ConsumeAsync(intent, Purpose(row), row.Id, source.Id, row.Amount, ct);
        var bank = await accounts.FindAsync("1110", ct) ?? throw new TreasuryError("treasury.account_missing");
        var counterpart = await accounts.FindAsync(source.IsInternal ? "3110" : "2140", ct) ?? throw new TreasuryError("treasury.account_missing");
        Guid? party = source.IsInternal ? null : (await parties.ResolveAsync("Treasury", "FundingPartner", source.Id.ToString("N"), source.Code, ct)).Id;
        var journal = await ledger.PostAsync(new("Treasury", row.Repayment ? "FundingRepaid" : "FundingReceived", row.Id.ToString("N"),
            $"funding:{row.Id:N}", date, "IRR", "Development funding transfer", [new(bank.Id, row.Repayment ? "Credit" : "Debit", new(row.Amount)),
                new(counterpart.Id, row.Repayment ? "Debit" : "Credit", new(row.Amount), party)]), ct);
        if (row.Repayment) source.Repaid = checked(source.Repaid + row.Amount);
        else source.Received = checked(source.Received + row.Amount);
        row.JournalId = journal.JournalEntryId;
        row.Status = "Completed";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Treasury", "TransferPosted", "FundingTransfer", row.Id);
    }

    public async Task AllocateAsync(Guid orderId, long merchantNetRial, DateOnly businessDate, CancellationToken ct)
    {
        RequireTransaction();
        var policy = config["Treasury:AllocationPolicy"];
        if (string.IsNullOrEmpty(policy) || policy == "Disabled" || merchantNetRial == 0) return;
        if (orderId == Guid.Empty || merchantNetRial < 0 || policy is not ("InternalFirst" or "ExternalFirst" or "Proportional" or "ExplicitAllocation"))
            throw new TreasuryError("treasury.invalid_allocation", 400);
        var prior = await db.Set<Allocation>().Where(x => x.OrderId == orderId).ToArrayAsync(ct);
        if (prior.Length > 0)
        {
            if (prior.Sum(x => x.Amount) != merchantNetRial) throw new TreasuryError("treasury.allocation_conflict");
            return;
        }
        var sources = await db.Set<FundingSource>().FromSqlInterpolated($"""
            SELECT s.* FROM treasury.funding_sources s
            WHERE s.effective_from <= {businessDate} AND s.effective_to > {businessDate}
                AND NOT EXISTS (SELECT 1 FROM treasury.funding_transfers t WHERE t.source_id=s.id AND t.repayment AND t.status IN ('PendingApproval','Approved','Processing'))
            ORDER BY s.id FOR UPDATE
            """).ToArrayAsync(ct);
        var now = clock.GetUtcNow();
        void Take(IEnumerable<FundingSource> rows, long requested)
        {
            foreach (var source in rows)
            {
                var amount = Math.Min(source.Available, requested);
                if (amount <= 0) continue;
                source.Allocated = checked(source.Allocated + amount);
                db.Add(new Allocation(orderId, source.Id, amount, now));
                requested -= amount;
            }
            if (requested != 0) throw new TreasuryError("treasury.insufficient_funding");
        }
        if (policy == "Proportional")
        {
            var internalShare = (long)((Int128)merchantNetRial * 4000 / 10000);
            Take(sources.Where(s => s.IsInternal), internalShare);
            Take(sources.Where(s => !s.IsInternal), merchantNetRial - internalShare);
        }
        else if (policy == "ExplicitAllocation") Take(sources.Where(s => s.Code == config["Treasury:SourceCode"]), merchantNetRial);
        else Take(sources.OrderByDescending(s => s.IsInternal == (policy == "InternalFirst")), merchantNetRial);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Treasury", "PurchaseFundingAllocated", "Order", orderId);
    }
}
