using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Merchants.Contracts;
using RY.Notifications.Contracts;
using RY.Orders.Application;
using RY.Orders.Contracts;
using RY.Orders.Domain;

namespace RY.Orders.Infrastructure;

internal sealed class SalesDesk(OrdersDbContext db, IMerchantQueries merchants, IMerchantSales sales,
    IDataProtectionProvider keys, TimeProvider clock, IAuditWriter audit, IHostEnvironment environment, INotificationPublisher notices) : ISalesDesk
{
    private readonly IDataProtector tokens = keys.CreateProtector("RY.Orders.Checkout.v1");
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    internal static DateOnly BusinessDate(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Tehran).DateTime);
    internal static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static long Amount(string? value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
        ? amount : throw new OrderError("order.invalid_amount", 400);
    private static OrderError Missing() => new("order.not_found", 404);

    private async Task<SalesScope> Access(Guid identity, Guid merchant, bool write, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || identity == Guid.Empty || merchant == Guid.Empty) throw Missing();
        if (write) await merchants.LockForCreditEligibilityAsync(merchant, ct);
        var scope = await sales.ScopeAsync(identity, merchant, ct) ?? throw Missing();
        if (write && !scope.CanSell) throw new OrderError("order.access_denied", 403);
        return scope;
    }

    public async Task<OrderView> Create(Guid identity, Guid merchant, Invoice invoice, string key, CancellationToken ct)
    {
        var scope = await Access(identity, merchant, true, ct);
        if (scope.BranchId.HasValue && scope.BranchId != invoice.BranchId) throw Missing();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120 || key.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(invoice.Reference) || invoice.Reference.Length > 100 || invoice.Reference.Any(char.IsControl) ||
            invoice.Description is not { Length: > 0 and <= 500 } || invoice.ValidMinutes is < 1 or > 1440)
            throw new OrderError("order.invalid_invoice", 400);
        var lines = (invoice.Items ?? []).Select(i => i is null ? throw new OrderError("order.invalid_line", 400) :
            new SaleLine(i.ProductReference, i.Description, i.Quantity, Amount(i.UnitPriceRial), Amount(i.DiscountRial))).ToArray();
        if (lines.Select(x => x.ProductReference).Distinct(StringComparer.Ordinal).Count() != lines.Length)
            throw new OrderError("order.duplicate_product_reference", 400);
        var gross = SaleLine.Gross(lines, invoice.AmountRial is null ? null : Amount(invoice.AmountRial));
        var reference = invoice.Reference.Trim();
        var fingerprint = Hash(JsonSerializer.Serialize(new { invoice.BranchId, invoice.TerminalId, reference, invoice.Description, invoice.ValidMinutes, gross, lines }));
        var original = await db.Orders.SingleOrDefaultAsync(x => x.MerchantId == merchant && x.Key == key, ct);
        if (original is not null)
        {
            if (original.Fingerprint != fingerprint) throw new OrderError("order.idempotency_conflict");
            return View(original, true);
        }
        if (await db.Orders.AnyAsync(x => x.MerchantId == merchant && x.Reference == reference, ct))
            throw new OrderError("order.duplicate_reference");
        var now = clock.GetUtcNow();
        var terms = await sales.QuoteAsync(merchant, invoice.BranchId, invoice.TerminalId, BusinessDate(now), gross, ct)
            ?? throw new OrderError("order.merchant_unavailable");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var order = new Purchase
        {
            MerchantId = merchant, BranchId = invoice.BranchId, TerminalId = invoice.TerminalId,
            Reference = reference, Description = invoice.Description, MerchantName = terms.MerchantName,
            Key = key, Fingerprint = fingerprint, TokenHash = Hash(token), ProtectedToken = tokens.Protect(token),
            LinesJson = JsonSerializer.Serialize(lines), GrossRial = gross, CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(invoice.ValidMinutes), AgreementId = terms.Agreement.ContractId,
            AgreementJson = JsonSerializer.Serialize(terms.Agreement), CommissionRial = terms.FeeRial, MerchantNetRial = terms.NetRial
        };
        db.Add(order);
        await Record(order, identity, "OrderCreated", ct);
        return View(order, true);
    }

    public async Task<OrderView[]> List(Guid identity, Guid merchant, Guid? order, int page, CancellationToken ct, bool confirmedOnly = false, OrderFilters? filters = null)
    {
        if (page is < 1 or > 100000) throw new OrderError("order.page", 400);
        var scope = await Access(identity, merchant, false, ct);
        var query = db.Orders.AsNoTracking().Where(x => x.MerchantId == merchant);
        if (scope.BranchId is { } branch) query = query.Where(x => x.BranchId == branch);
        if (order.HasValue) query = query.Where(x => x.Id == order);
        if (confirmedOnly) query = query.Where(x => x.ConfirmedAtUtc != null);
        if (filters is not null)
        {
            if (filters.Reference?.Trim() is { Length: > 0 } reference)
            {
                if (reference.Length > 100) throw new OrderError("order.invalid_filter", 400);
                if (reference.StartsWith("RY-ORD-", StringComparison.OrdinalIgnoreCase) &&
                    long.TryParse(reference.AsSpan(7), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
                    query = query.Where(x => x.Reference == reference || x.Sequence == sequence);
                else query = query.Where(x => x.Reference.Contains(reference));
            }
            if (filters.Status is { Length: > 0 } status)
            {
                if (!Enum.TryParse<Phase>(status, out var phase) || phase.ToString() != status)
                    throw new OrderError("order.invalid_filter", 400);
                query = query.Where(x => x.Status == phase);
            }
            if (filters.BranchId is { } branchFilter) query = query.Where(x => x.BranchId == branchFilter);
            if (filters.TerminalId is { } terminal) query = query.Where(x => x.TerminalId == terminal);
            var min = new DateOnly(1900, 1, 1);
            var max = new DateOnly(9998, 12, 31);
            if (filters.From > filters.Through || filters.From < min || filters.Through < min || filters.From > max || filters.Through > max)
                throw new OrderError("order.invalid_filter", 400);
            if (filters.From is { } from)
            {
                var start = TehranMidnight(from);
                query = confirmedOnly ? query.Where(x => x.ConfirmedAtUtc >= start) : query.Where(x => x.CreatedAtUtc >= start);
            }
            if (filters.Through is { } through)
            {
                var end = TehranMidnight(through.AddDays(1));
                query = confirmedOnly ? query.Where(x => x.ConfirmedAtUtc < end) : query.Where(x => x.CreatedAtUtc < end);
            }
        }
        var rows = await query.OrderByDescending(x => x.Sequence).Skip((page - 1) * 50).Take(50).ToListAsync(ct);
        return rows.Select(x => View(x, scope.CanSell && !confirmedOnly)).ToArray();
    }

    private static DateTimeOffset TehranMidnight(DateOnly day) => new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Tehran));

    public async Task<MerchantSalesOverview> Overview(Guid identity, Guid merchant, int days, CancellationToken ct)
    {
        if (days is not (7 or 30 or 90)) throw new OrderError("order.invalid_period", 400);
        var scope = await Access(identity, merchant, false, ct);
        var through = BusinessDate(clock.GetUtcNow());
        var from = through.AddDays(1 - days);
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), Tehran));
        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(through.AddDays(1).ToDateTime(TimeOnly.MinValue), Tehran));
        var query = db.Orders.AsNoTracking().Where(x => x.MerchantId == merchant);
        if (scope.BranchId is { } branch) query = query.Where(x => x.BranchId == branch);
        var confirmed = query.Where(x => x.ConfirmedAtUtc >= start && x.ConfirmedAtUtc < end);
        var totals = await confirmed.GroupBy(_ => 1).Select(g => new
        {
            Count = g.LongCount(), Gross = g.Sum(x => (decimal)x.GrossRial),
            Fee = g.Sum(x => (decimal)x.CommissionRial), Net = g.Sum(x => (decimal)x.MerchantNetRial)
        }).SingleOrDefaultAsync(ct);
        var pending = await query.LongCountAsync(x => x.CreatedAtUtc >= start && x.CreatedAtUtc < end &&
            (x.Status == Phase.AwaitingCustomer || x.Status == Phase.CheckoutStarted || x.Status == Phase.CreditReserved ||
             x.Status == Phase.AwaitingInitialPayment || x.Status == Phase.ProcessingConfirmation ||
             x.Status == Phase.PendingResolution || x.Status == Phase.CancelRequested), ct);
        var recent = await confirmed.OrderByDescending(x => x.ConfirmedAtUtc).ThenByDescending(x => x.Sequence).Take(5)
            .Select(x => new { x.Id, x.Sequence, x.Reference, x.GrossRial }).ToArrayAsync(ct);
        static string Exact(decimal amount) => amount.ToString("0", CultureInfo.InvariantCulture);
        return new(from, through, totals?.Count ?? 0, pending, Exact(totals?.Gross ?? 0), Exact(totals?.Fee ?? 0),
            Exact(totals?.Net ?? 0), recent.Select(x => new MerchantRecentSale(x.Id,
                "RY-ORD-" + x.Sequence.ToString("D8", CultureInfo.InvariantCulture), x.Reference, Exact(x.GrossRial))).ToArray());
    }

    public async Task<OrderView> Cancel(Guid identity, Guid merchant, Guid order, CancellationToken ct)
    {
        var scope = await Access(identity, merchant, true, ct);
        var sale = await db.Orders.SingleOrDefaultAsync(x => x.MerchantId == merchant && x.Id == order, ct) ?? throw Missing();
        if (scope.BranchId.HasValue && scope.BranchId != sale.BranchId) throw Missing();
        if (sale.Status is Phase.Cancelled or Phase.CancelRequested) return View(sale, false);
        if (sale.Status is not (Phase.AwaitingCustomer or Phase.CheckoutStarted or Phase.AwaitingInitialPayment))
            throw new OrderError("order.cancellation_unavailable");
        sale.Transition(sale.ReservationId.HasValue ? Phase.CancelRequested : Phase.Cancelled);
        await Record(sale, identity, sale.Status == Phase.CancelRequested ? "OrderCancellationRequested" : "OrderCancelled", ct);
        return View(sale, false);
    }

    internal async Task Record(Purchase sale, Guid? actor, string action, CancellationToken ct)
    {
        if (action is "OrderCreated" or "PurchaseConfirmed" or "PurchaseFailed" or "OrderExpired" or "OrderCancelled" or "RefundCompleted" or "RefundFailed")
        {
            var targets = await db.Set<ApiClient>().Where(c => c.MerchantId == sale.MerchantId && c.TerminalId == sale.TerminalId &&
                c.Subscribed && c.RevokedAt == null).Select(c => c.Id).ToArrayAsync(ct);
            foreach (var target in targets)
            {
                var now = clock.GetUtcNow();
                var eventId = Guid.NewGuid();
                db.Add(new Delivery { Id = eventId, ClientId = target, OrderId = sale.Id, OrderVersion = sale.Version,
                    Event = action, NextAttempt = now, Payload = JsonSerializer.Serialize(new { eventId, version = 1, type = action,
                        orderId = sale.Id, status = sale.Status.ToString(), atUtc = now }) });
            }
        }
        db.Add(new Transition(sale.Id, sale.Version, sale.Status.ToString(), actor, clock.GetUtcNow(),
            Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N")));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Orders", action, "Order", sale.Id, actorId: actor);
        if (sale.CustomerId is { } customer && (action switch
        {
            "PurchaseConfirmed" => NoticeKind.PurchaseConfirmed,
            "PurchaseFailed" or "ReservationDeclined" => NoticeKind.PurchaseFailed,
            "CheckoutPaymentAttempted" when sale.Status == Phase.PendingResolution => NoticeKind.PaymentRequiresInvestigation,
            _ => (NoticeKind?)null
        }) is { } kind)
            await notices.PublishAsync(NoticeAudience.Customer, customer, kind, sale.Id, ct);
    }

    internal OrderView View(Purchase sale, bool issueLink, bool merchant = true)
    {
        var live = sale.Status == Phase.AwaitingCustomer && sale.ExpiresAtUtc > clock.GetUtcNow();
        return new(sale.Id, sale.Number, sale.Reference, sale.MerchantName, sale.Description,
            sale.GrossRial.ToString(CultureInfo.InvariantCulture), sale.Status == Phase.AwaitingCustomer && !live ? "Expired" : sale.Status.ToString(),
            sale.ExpiresAtUtc, sale.ImmediateRial?.ToString(CultureInfo.InvariantCulture), sale.PrincipalRial?.ToString(CultureInfo.InvariantCulture),
            sale.ContractId, sale.JournalId, sale.BranchId, sale.TerminalId, sale.CreatedAtUtc,
            merchant ? sale.CommissionRial.ToString(CultureInfo.InvariantCulture) : null,
            merchant ? sale.MerchantNetRial.ToString(CultureInfo.InvariantCulture) : null,
            merchant && issueLink && live ? tokens.Unprotect(sale.ProtectedToken) : null);
    }
}
