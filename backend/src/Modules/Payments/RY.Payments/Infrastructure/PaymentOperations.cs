using System.Diagnostics;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Credit.Contracts;
using RY.Payments.Application;
using RY.Payments.Contracts;
using RY.Payments.Domain;

namespace RY.Payments.Infrastructure;

internal sealed class LocalProvider(PaymentsDbContext db, TimeProvider clock, IHostEnvironment environment) : IPaymentProvider
{
    public Task<Attempt?> InquireAsync(Guid intentId, CancellationToken ct) =>
        db.Set<Attempt>().AsNoTracking().Where(x => x.IntentId == intentId).OrderByDescending(x => x.SequenceNumber).FirstOrDefaultAsync(ct);

    public async Task<Attempt> StartAsync(Intent intent, Simulation mode, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || !Enum.IsDefined(mode)) throw new PaymentException("payment.simulation_forbidden");
        var old = await InquireAsync(intent.Id, ct);
        if (old is not null)
        {
            if (old.Mode != mode) throw new PaymentException("payment.attempt_conflict");
            return old;
        }
        var now = clock.GetUtcNow();
        var sequence = (await db.Set<Attempt>().Where(x => x.IntentId == intent.Id).Select(x => (int?)x.SequenceNumber).MaxAsync(ct) ?? 0) + 1;
        var attempt = new Attempt(intent.Id, sequence, $"SIM-{Guid.NewGuid():N}", mode, intent.AmountRial, now, now.AddSeconds(5));
        db.Add(attempt);
        await db.SaveChangesAsync(ct);
        return attempt;
    }
}

internal sealed class PaymentOperations(PaymentsDbContext db, IPaymentProvider provider, TimeProvider clock,
    IAuditWriter audit, IHostEnvironment environment) : IPaymentOperations, ICreditPaymentVerification, IPaymentReconciliation
{
    public Task<decimal> UnsettledPspTotalAsync(CancellationToken ct) => db.Set<Evidence>()
        .Where(e => (e.Purpose == PaymentPurpose.PurchaseInitialPayment || e.Purpose == PaymentPurpose.InstallmentRepayment ||
            e.Purpose == PaymentPurpose.PartialRepayment || e.Purpose == PaymentPurpose.EarlySettlement) &&
            db.Set<Consumption>().Any(c => c.EvidenceId == e.Id) &&
            !db.Set<PspDeposit>().Any(d => d.ReceiptId == e.IntentId && d.JournalId != null))
        .SumAsync(e => (decimal)e.AmountRial, ct);
    public Task<ReceiptMatch[]> MatchAsync(string[] references, CancellationToken ct) => db.Set<Evidence>().AsNoTracking()
        .Where(e => references.Contains(e.ProviderReference)).Select(e => new ReceiptMatch(e.ProviderReference,
            e.Purpose, e.AmountRial, db.Set<Consumption>().Any(c => c.EvidenceId == e.Id))).ToArrayAsync(ct);

    public Task<long> CountUnappliedAsync(CancellationToken ct) => db.Set<Evidence>().AsNoTracking()
        .LongCountAsync(e => !db.Set<Consumption>().Any(c => c.EvidenceId == e.Id), ct);

    private async Task Lock(string key, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || Transaction.Current is null) throw new PaymentException("payment.transaction_required");
        await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({"ry.payments:" + key},0))", ct);
    }

    public async Task<PaymentResult> InitiateAsync(PaymentRequest request, CancellationToken ct)
    {
        var intent = new Intent(request, clock.GetUtcNow(), Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"));
        await Lock($"{request.Purpose}:{request.BusinessId:N}", ct);
        var old = await db.Set<Intent>().AsNoTracking().FirstOrDefaultAsync(x => x.Purpose == request.Purpose &&
            (x.BusinessId == request.BusinessId || (x.Key == request.Key && x.PartyId == request.PartyId)), ct);
        if (old is not null)
        {
            if (!old.Matches(request.Purpose, request.BusinessId, request.PartyId, request.AmountRial) || old.Key != request.Key)
                throw new PaymentException("payment.idempotency_conflict");
            return await Result(old, ct);
        }
        db.Add(intent);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Payments", "PaymentInitiated", "Intent", intent.Id);
        return await Result(intent, ct);
    }

    private async Task<PaymentResult> Result(Intent intent, CancellationToken ct)
    {
        var proof = await db.Set<Evidence>().AsNoTracking().SingleOrDefaultAsync(x => x.IntentId == intent.Id, ct);
        return new(intent.Id, intent.Purpose, intent.BusinessId, intent.PartyId, intent.AmountRial, intent.Status,
            proof?.Id, proof?.ProviderReference, intent.CreatedAtUtc);
    }

    public async Task<PaymentResult?> FindAsync(Guid id, CancellationToken ct) =>
        await db.Set<Intent>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } intent ? await Result(intent, ct) : null;

    public async Task<IReadOnlyList<PaymentResult>> RecentAsync(PaymentStatus? status, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new PaymentException("payment.invalid_page");
        var records = db.Set<Intent>().AsNoTracking();
        if (status.HasValue) records = records.Where(i => i.Status == status.Value);
        return await (from i in records
                      join e in db.Set<Evidence>() on i.Id equals e.IntentId into proofs
                      from proof in proofs.DefaultIfEmpty()
                      orderby i.CreatedAtUtc descending, i.Id
                      select new PaymentResult(i.Id, i.Purpose, i.BusinessId, i.PartyId, i.AmountRial, i.Status,
                          proof == null ? null : proof.Id, proof == null ? null : proof.ProviderReference, i.CreatedAtUtc))
            .Skip((page - 1) * 50).Take(50).ToListAsync(ct);
    }

    public Task<PaymentResult> SimulateAsync(Guid id, Simulation scenario, CancellationToken ct) => VerifyProvider(id, scenario, ct);
    public Task<PaymentResult> InquireAsync(Guid id, CancellationToken ct) => VerifyProvider(id, null, ct);

    private async Task<PaymentResult> VerifyProvider(Guid id, Simulation? scenario, CancellationToken ct)
    {
        await Lock(id.ToString("N"), ct);
        var intent = await db.Set<Intent>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new PaymentException("payment.not_found");
        await db.Entry(intent).ReloadAsync(ct);
        if (scenario is { } mode) await provider.StartAsync(intent, mode, ct);
        if (await provider.InquireAsync(id, ct) is not { } attempt) return await Result(intent, ct);
        var previous = intent.Status;
        if (intent.Verify(attempt, clock.GetUtcNow()) is { } proof) db.Add(proof);
        if (previous != intent.Status)
        {
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync("Payments", "PaymentVerified", "Intent", intent.Id, reasonCode: intent.Status.ToString());
        }
        return await Result(intent, ct);
    }

    public async Task<PaymentResult> ConsumeAsync(Guid id, PaymentPurpose purpose, Guid businessId, Guid partyId, long amountRial, CancellationToken ct)
    {
        await Lock(id.ToString("N"), ct);
        var verified = await FindAsync(id, ct);
        if (verified is not { Status: PaymentStatus.Succeeded, EvidenceId: { } proofId } || verified.Purpose != purpose ||
            verified.BusinessId != businessId || verified.PartyId != partyId || verified.AmountRial != amountRial ||
            !await db.Set<Evidence>().AnyAsync(x => x.Id == proofId && x.BusinessId == businessId && x.Purpose == purpose &&
                x.PartyId == partyId && x.AmountRial == amountRial, ct)) throw new PaymentException("payment.evidence_mismatch");
        if (await db.Set<Consumption>().AnyAsync(x => x.EvidenceId == proofId, ct)) throw new PaymentException("payment.already_consumed");
        db.Add(new Consumption(proofId, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Payments", "EvidenceConsumed", "Evidence", proofId);
        return verified;
    }

    public async Task<CreditPaymentOutcome?> VerifyAsync(CaptureCredit command, long immediatePaymentRial, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || Transaction.Current is null || immediatePaymentRial < 0) return null;
        if (immediatePaymentRial == 0) return command.PaymentConfirmationReference is null ? CreditPaymentOutcome.Confirmed : null;
        if (!Guid.TryParse(command.PaymentConfirmationReference, out var id)) return null;
        await Lock(id.ToString("N"), ct);
        var payment = await FindAsync(id, ct);
        if (payment is not { Purpose: PaymentPurpose.PurchaseInitialPayment } || payment.PartyId != command.CustomerId ||
            payment.BusinessId != command.ReservationId || payment.AmountRial != immediatePaymentRial) return null;
        if (payment.Status == PaymentStatus.Succeeded)
        {
            await ConsumeAsync(id, payment.Purpose, command.ReservationId, command.CustomerId, immediatePaymentRial, ct);
            return CreditPaymentOutcome.Confirmed;
        }
        return payment.Status is PaymentStatus.Cancelled or PaymentStatus.Failed ? CreditPaymentOutcome.Failed : CreditPaymentOutcome.Unknown;
    }
}
