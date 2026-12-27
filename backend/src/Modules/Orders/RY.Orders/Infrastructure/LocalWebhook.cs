using System.Security.Cryptography;
using System.Text.Json;
using System.Transactions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Orders.Domain;

namespace RY.Orders.Infrastructure;

// The only receiver is in-process; no URL is accepted or resolved by the worker.
internal sealed class LocalWebhook(OrdersDbContext db, IDataProtectionProvider keys, TimeProvider clock, IHostEnvironment env)
{
    private const int MaxAttempts = 6;
    private readonly IDataProtector protector = keys.CreateProtector("RY.Orders.LocalWebhook.v1");
    private sealed record Envelope(Guid EventId, Guid ClientId, DateTimeOffset SentAt, string Payload);

    public Task<Guid[]> Scan(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Set<Delivery>().Where(x => x.DeliveredAt == null && x.Attempts < MaxAttempts && x.NextAttempt <= now)
            .OrderBy(x => x.NextAttempt).ThenBy(x => x.Id).Select(x => x.Id).Take(100).ToArrayAsync(ct);
    }

    public async Task Deliver(Guid id, CancellationToken ct)
    {
        if (!env.IsDevelopment()) throw new InvalidOperationException("Development receiver only");
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(30) },
            TransactionScopeAsyncFlowOption.Enabled);
        var now = clock.GetUtcNow();
        var delivery = await db.Set<Delivery>().FromSqlInterpolated($"SELECT * FROM orders.webhook_outbox WHERE id={id} FOR UPDATE SKIP LOCKED")
            .SingleOrDefaultAsync(ct);
        if (delivery is not null && delivery.DeliveredAt is null && delivery.Attempts < MaxAttempts && delivery.NextAttempt <= now)
        {
            var client = await db.Set<ApiClient>().AsNoTracking().SingleAsync(x => x.Id == delivery.ClientId, ct);
            string result;
            delivery.Attempts++;
            if (client.RevokedAt.HasValue || !client.Subscribed)
            {
                result = "DestinationDisabled";
                delivery.NextAttempt = DateTimeOffset.MaxValue;
            }
            else
            {
                try
                {
                    var message = protector.Protect(JsonSerializer.Serialize(new Envelope(id, client.Id, now, delivery.Payload)));
                    var verified = JsonSerializer.Deserialize<Envelope>(protector.Unprotect(message));
                    if (verified is null || verified.EventId != id || verified.ClientId != client.Id ||
                        (clock.GetUtcNow() - verified.SentAt).Duration() > TimeSpan.FromMinutes(5))
                        throw new CryptographicException("Invalid local delivery envelope");
                    var seen = await db.Set<LocalReceipt>().AnyAsync(x => x.DeliveryId == id, ct);
                    if (!seen) db.Add(new LocalReceipt(id, now, verified.Payload));
                    delivery.DeliveredAt = now;
                    result = seen ? "DuplicateAcknowledged" : "Delivered";
                }
                catch (CryptographicException)
                {
                    result = "AuthenticationError";
                    delivery.NextAttempt = now.AddSeconds(1 << delivery.Attempts);
                }
            }
            db.Add(new DeliveryAttempt(id, delivery.Attempts, now, result));
            await db.SaveChangesAsync(ct);
        }
        tx.Complete();
    }
}
