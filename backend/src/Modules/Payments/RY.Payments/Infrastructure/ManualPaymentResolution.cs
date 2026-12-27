using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Payments.Contracts;
using RY.Payments.Domain;

namespace RY.Payments.Infrastructure;

internal sealed class ManualPaymentResolution(PaymentsDbContext db, IAuditWriter audit, IHostEnvironment env,
    TimeProvider clock) : IManualPaymentResolution
{
    private static PaymentResolutionView View(PaymentResolution row) => new(row.Id, row.IntentId, row.Outcome,
        row.Reason, row.ActorId, row.Status, row.RequestedAtUtc, row.CompletedAtUtc);

    private async Task Lock(Guid intentId, CancellationToken ct) =>
        _ = await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({"ry.payments:" + intentId.ToString("N")},0))", ct);

    public async Task<PaymentResolutionView> RequestAsync(Guid actor, Guid intentId, string key,
        ManualPaymentResolutionInput input, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || actor == Guid.Empty || intentId == Guid.Empty ||
            key is not { Length: > 0 and <= 120 } || key.Any(char.IsControl) ||
            input.Outcome is not ("Succeeded" or "Failed") || input.Reason is not { Length: > 0 and <= 500 } ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Any(char.IsControl))
            throw new PaymentException("payment.resolution_invalid");
        var outcome = Enum.Parse<PaymentStatus>(input.Outcome);
        await Lock(intentId, ct);
        if (await db.Set<PaymentResolution>().SingleOrDefaultAsync(x => x.IntentId == intentId && x.Key == key, ct) is { } replay)
            return replay.Outcome == outcome && replay.Reason == input.Reason && replay.ActorId == actor
                ? View(replay) : throw new PaymentException("payment.resolution_conflicting_key");
        var intent = await db.Set<Intent>().SingleOrDefaultAsync(x => x.Id == intentId, ct) ?? throw new PaymentException("payment.not_found");
        if (intent.Status != PaymentStatus.PendingResolution) throw new PaymentException("payment.resolution_unavailable");
        if (await db.Set<PaymentResolution>().AnyAsync(x => x.IntentId == intentId, ct))
            throw new PaymentException("payment.resolution_already_requested");
        var row = new PaymentResolution { IntentId = intentId, Key = key, Outcome = outcome, Reason = input.Reason,
            ActorId = actor, Status = "Requested", RequestedAtUtc = clock.GetUtcNow() };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Payments", "PaymentResolutionRequested", "PaymentResolution", row.Id,
            reasonCode: input.Outcome, actorId: actor);
        return View(row);
    }

    public async Task<PaymentResolutionView[]> ListAsync(string? status, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100_000 || status is not (null or "Requested" or "Applied" or "Superseded"))
            throw new PaymentException("payment.resolution_filter");
        var query = db.Set<PaymentResolution>().AsNoTracking();
        if (status is not null) query = query.Where(x => x.Status == status);
        return (await query.OrderByDescending(x => x.RequestedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * 100).Take(100)
            .ToArrayAsync(ct)).Select(View).ToArray();
    }

    internal Task<Guid[]> Scan(CancellationToken ct) => db.Set<PaymentResolution>().AsNoTracking()
        .Where(x => x.Status == "Requested").OrderBy(x => x.RequestedAtUtc).ThenBy(x => x.Id).Take(100)
        .Select(x => x.Id).ToArrayAsync(ct);

    internal async Task Apply(Guid id, CancellationToken ct)
    {
        if (!env.IsDevelopment()) throw new PaymentException("payment.resolution_forbidden");
        var intentId = await db.Set<PaymentResolution>().AsNoTracking().Where(x => x.Id == id)
            .Select(x => x.IntentId).SingleOrDefaultAsync(ct);
        if (intentId == Guid.Empty) throw new PaymentException("payment.resolution_not_found");
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(30) },
            TransactionScopeAsyncFlowOption.Enabled);
        await Lock(intentId, ct);
        var row = await db.Set<PaymentResolution>().SingleAsync(x => x.Id == id, ct);
        if (row.Status != "Requested") { tx.Complete(); return; }
        var intent = await db.Set<Intent>().SingleAsync(x => x.Id == intentId, ct);
        var now = clock.GetUtcNow();
        row.CompletedAtUtc = now;
        if (intent.Status != PaymentStatus.PendingResolution)
        {
            // A late provider receipt won the race. Keep it authoritative; never overwrite it with an operator decision.
            row.Status = "Superseded";
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync("Payments", "PaymentResolutionSuperseded", "PaymentResolution", row.Id,
                reasonCode: intent.Status.ToString(), actorId: row.ActorId);
            tx.Complete();
            return;
        }
        var sequence = (await db.Set<Attempt>().Where(x => x.IntentId == intent.Id).Select(x => (int?)x.SequenceNumber).MaxAsync(ct) ?? 0) + 1;
        var attempt = new Attempt(intent.Id, sequence, $"OPS-{row.Id:N}",
            row.Outcome == PaymentStatus.Succeeded ? Simulation.Success : Simulation.Failure, intent.AmountRial, now, now);
        var evidence = intent.Verify(attempt, now, "RY-OPS");
        db.Add(attempt);
        if (evidence is not null) db.Add(evidence);
        row.Status = "Applied";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Payments", "PaymentResolutionApplied", "PaymentResolution", row.Id,
            reasonCode: row.Outcome.ToString(), actorId: row.ActorId);
        tx.Complete();
    }
}
