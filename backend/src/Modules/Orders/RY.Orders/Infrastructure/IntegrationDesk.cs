using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Merchants.Contracts;
using RY.Orders.Application;
using RY.Orders.Contracts;
using RY.Orders.Domain;

namespace RY.Orders.Infrastructure;

internal sealed class IntegrationDesk(OrdersDbContext db, IMerchantSales sales, IMerchantQueries merchants,
    IAuditWriter audit, IHostEnvironment environment, TimeProvider clock) : IIntegrationDesk
{
    private static readonly string[] Allowed = ["create", "read", "cancel", "refund", "webhooks"];
    private static OrderError Denied() => new("client.forbidden", 403);
    private static byte[] Digest(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
    private static ClientView View(ApiClient row, string? credential = null) =>
        new(row.Id, row.TerminalId, row.Scopes, row.Subscribed, row.RevokedAt.HasValue, credential);

    private async Task Owner(Guid identity, Guid merchant, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) throw Denied();
        await merchants.LockForCreditEligibilityAsync(merchant, ct);
        if (await sales.ScopeAsync(identity, merchant, ct) is not { CanManageClients: true }) throw Denied();
    }

    public async Task<ClientView> Issue(Guid owner, Guid merchant, ClientRegistration input, CancellationToken ct)
    {
        await Owner(owner, merchant, ct);
        if (input.Scopes is not { Length: > 0 and <= 5 } || input.Scopes.Any(s => !Allowed.Contains(s)) ||
            await merchants.GetTerminalStatus(merchant, input.TerminalId, SalesDesk.BusinessDate(clock.GetUtcNow()), ct) is not { Operational: true })
            throw new OrderError("client.invalid_registration", 400);
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var row = new ApiClient { MerchantId = merchant, TerminalId = input.TerminalId, OwnerId = owner,
            Scopes = input.Scopes.Distinct().ToArray(), SecretDigest = Digest(secret), CreatedAt = clock.GetUtcNow() };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", "ClientRegistered", "ApiClient", row.Id, actorId: owner);
        return View(row, $"{row.Id:N}.{secret}");
    }

    public async Task<ClientView> Change(Guid owner, Guid merchant, Guid client, bool revoke, CancellationToken ct)
    {
        await Owner(owner, merchant, ct);
        var row = await db.Set<ApiClient>().SingleOrDefaultAsync(x => x.MerchantId == merchant && x.Id == client, ct) ?? throw Denied();
        if (row.RevokedAt.HasValue) throw Denied();
        string? credential = null;
        if (revoke) { row.RevokedAt = clock.GetUtcNow(); row.Subscribed = false; }
        else
        {
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            row.SecretDigest = Digest(secret);
            credential = $"{row.Id:N}.{secret}";
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", revoke ? "ClientRevoked" : "ClientRotated", "ApiClient", client, actorId: owner);
        return View(row, credential);
    }

    public async Task<ClientView[]> List(Guid owner, Guid merchant, CancellationToken ct)
    {
        await Owner(owner, merchant, ct);
        var rows = await db.Set<ApiClient>().Where(x => x.MerchantId == merchant).OrderByDescending(x => x.CreatedAt).Take(100).ToArrayAsync(ct);
        return rows.Select(x => View(x)).ToArray();
    }

    public async Task<Capability?> Authenticate(string credential, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || credential.Length != 97 || credential[32] != '.' || !Guid.TryParseExact(credential[..32], "N", out var id)) return null;
        var row = await db.Set<ApiClient>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null || !CryptographicOperations.FixedTimeEquals(Digest(credential[33..]), row.SecretDigest)) return null;
        await merchants.LockForCreditEligibilityAsync(row.MerchantId, ct);
        row = await db.Set<ApiClient>().SingleAsync(x => x.Id == id, ct);
        if (row.RevokedAt.HasValue || !CryptographicOperations.FixedTimeEquals(Digest(credential[33..]), row.SecretDigest) ||
            await sales.ScopeAsync(row.OwnerId, row.MerchantId, ct) is not { CanManageClients: true } ||
            await merchants.GetTerminalStatus(row.MerchantId, row.TerminalId, SalesDesk.BusinessDate(clock.GetUtcNow()), ct) is not { Operational: true }) return null;
        return new(row.Id, row.MerchantId, row.TerminalId, row.OwnerId, row.Scopes);
    }

    public async Task Subscribe(Guid id, string receiver, CancellationToken ct)
    {
        if (receiver != "local:ry-test") throw new OrderError("client.invalid_receiver", 400);
        var row = await db.Set<ApiClient>().SingleAsync(x => x.Id == id && x.RevokedAt == null, ct);
        row.Subscribed = true;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", "LocalReceiverRegistered", "ApiClient", id, actorId: row.OwnerId);
    }

    public Task<DeliveryView[]> History(Guid id, CancellationToken ct) => db.Set<Delivery>().Where(x => x.ClientId == id)
        .OrderByDescending(x => x.NextAttempt).Take(100).Select(x => new DeliveryView(x.Id, x.OrderId, x.Event, x.Attempts, x.DeliveredAt)).ToArrayAsync(ct);
}
