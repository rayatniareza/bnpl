using System.Globalization;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RY.Credit.Contracts;
using RY.Merchants.Contracts;
using RY.Orders.Contracts;
using RY.Orders.Domain;
using RY.Payments.Contracts;

namespace RY.Orders.Infrastructure;

internal sealed class CheckoutWorker(IServiceScopeFactory services, TimeProvider clock, IHostEnvironment environment,
    IConfiguration config, ILogger<CheckoutWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!environment.IsDevelopment() || !config.GetValue<bool>("DevelopmentAuth:Enabled") ||
            !config.GetValue("Orders:WorkerEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scan = services.CreateAsyncScope();
                var ids = await scan.ServiceProvider.GetRequiredService<CheckoutProcessor>().Scan(stoppingToken);
                foreach (var id in ids)
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<CheckoutProcessor>().Process(id, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError("Checkout {OrderId} retained for recovery: {FailureType}", id, ex.GetType().Name);
                    }
                }
                foreach (var id in await scan.ServiceProvider.GetRequiredService<Refunds>().Scan(stoppingToken))
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<Refunds>().Process(id, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError("Refund {RefundId} retained: {FailureType}", id, ex.GetType().Name);
                    }
                }
                var deliveries = await scan.ServiceProvider.GetRequiredService<LocalWebhook>().Scan(stoppingToken);
                foreach (var id in deliveries)
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<LocalWebhook>().Deliver(id, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError("Local webhook {EventId} retained: {FailureType}", id, ex.GetType().Name);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Order scan unavailable: {FailureType}", ex.GetType().Name);
            }
        }
    }
}

internal sealed class CheckoutProcessor(OrdersDbContext db, SalesDesk desk, TimeProvider clock, IMerchantQueries merchants,
    IMerchantSales sales, ICreditReservationService reservations, ICreditCaptureService capture, IPaymentOperations payments,
    IHostEnvironment environment, PurchaseConfirmation confirmation)
{
    public Task<Guid[]> Scan(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Orders.AsNoTracking().Where(x => x.Status == Phase.CancelRequested || x.Status == Phase.CheckoutStarted || x.Status == Phase.ProcessingConfirmation ||
            x.Status == Phase.PendingResolution || ((x.Status == Phase.AwaitingCustomer || x.Status == Phase.AwaitingInitialPayment) && x.ExpiresAtUtc <= now))
            .OrderBy(x => x.Sequence).Select(x => x.Id).Take(100).ToArrayAsync(ct);
    }

    public async Task Process(Guid id, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) throw new InvalidOperationException("Development checkout only");
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
            TransactionScopeAsyncFlowOption.Enabled);
        var sale = await db.Orders.FromSqlInterpolated($"SELECT * FROM orders.purchases WHERE id={id} FOR UPDATE SKIP LOCKED")
            .SingleOrDefaultAsync(ct);
        if (sale is not null) await Advance(sale, ct);
        tx.Complete();
    }

    private async Task Advance(Purchase sale, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var reference = sale.Id.ToString("N");
        if (sale.Status == Phase.CancelRequested)
        {
            var cancelledIntent = sale.IntentId ?? throw new OrderError("order.invalid_intent");
            var cancellation = await payments.SimulateAsync(cancelledIntent, Simulation.Cancel, ct);
            if (cancellation.Status != PaymentStatus.Cancelled) throw new OrderError("order.recovery_required");
            await reservations.ReleaseAsync(new(sale.ReservationId!.Value, sale.CustomerId!.Value, $"cancelled:{reference}"), ct);
            sale.Transition(Phase.Cancelled);
            await desk.Record(sale, null, "OrderCancelled", ct);
            return;
        }
        if (sale.ExpiresAtUtc <= now && sale.Status is Phase.AwaitingCustomer or Phase.CheckoutStarted or Phase.AwaitingInitialPayment)
        {
            if (sale.ReservationId is { } held)
                await reservations.ReleaseAsync(new(held, sale.CustomerId!.Value, $"expired:{reference}"), ct);
            sale.Transition(Phase.Expired);
            await desk.Record(sale, null, "OrderExpired", ct);
            return;
        }
        if (sale.Status == Phase.CheckoutStarted)
        {
            await merchants.LockForCreditEligibilityAsync(sale.MerchantId, ct);
            var terms = await sales.QuoteAsync(sale.MerchantId, sale.BranchId, sale.TerminalId, SalesDesk.BusinessDate(now), sale.GrossRial, ct);
            if (terms?.Agreement.ContractId != sale.AgreementId)
            {
                sale.Transition(Phase.Failed);
                await desk.Record(sale, null, "MerchantNoLongerEligible", ct);
                return;
            }
            ReservationView reservation;
            try
            {
                reservation = await reservations.ReserveAsync(new(sale.FacilityId!.Value, sale.CustomerId!.Value, sale.MerchantId,
                    sale.TerminalId, sale.GrossRial, reference, $"reserve:{reference}"), ct);
            }
            catch (CreditOperationException ex) when (ex.Status is 400 or 403 or 404 or 409 or 422)
            {
                sale.Transition(Phase.Failed);
                await desk.Record(sale, null, "ReservationDeclined", ct);
                return;
            }
            sale.Reserve(reservation.Id, long.Parse(reservation.ReservedPrincipalRial, CultureInfo.InvariantCulture),
                long.Parse(reservation.ImmediatePaymentRial, CultureInfo.InvariantCulture));
            await desk.Record(sale, null, "CreditReserved", ct);
            var intent = sale.ImmediateRial > 0 ? await payments.InitiateAsync(new(PaymentPurpose.PurchaseInitialPayment,
                reservation.Id, reservation.CustomerId, sale.ImmediateRial.Value, $"initial:{reference}"), ct) : null;
            sale.StartPayment(intent?.Id);
            await desk.Record(sale, null, "InitialPaymentRequested", ct);
            return;
        }
        if (sale.Status is not (Phase.PendingResolution or Phase.ProcessingConfirmation)) return;
        var payment = sale.IntentId is { } intentId ? await payments.InquireAsync(intentId, ct) : null;
        var unresolved = payment?.Status is PaymentStatus.PendingResolution or PaymentStatus.Pending;
        if (payment?.Status == PaymentStatus.Succeeded || sale.ImmediateRial == 0)
        {
            if (sale.Status == Phase.PendingResolution)
            {
                // Commit a newly observed delayed receipt before trying the financial transaction.
                sale.Transition(Phase.ProcessingConfirmation);
                await desk.Record(sale, null, "PaymentResolved", ct);
                return;
            }
            var reservation = await reservations.GetReservationAsync(sale.ReservationId!.Value, sale.CustomerId!.Value, ct)
                ?? throw new OrderError("order.reservation_missing");
            if (now >= sale.ExpiresAtUtc || now >= reservation.ExpiresAtUtc)
            {
                if (payment?.Status == PaymentStatus.Succeeded) await confirmation.RecognizeLateReceipt(sale, ct);
                else
                {
                    await reservations.ReleaseAsync(new(reservation.Id, reservation.CustomerId, $"expired:{reference}"), ct);
                    sale.Transition(Phase.Expired);
                    await desk.Record(sale, null, "OrderExpired", ct);
                }
            }
            else await confirmation.Apply(sale, ct);
            return;
        }
        var heldPayment = await capture.CaptureAsync(new(sale.ReservationId!.Value, sale.CustomerId!.Value, reference,
            sale.IntentId?.ToString("N"), $"{(unresolved ? "protect" : "capture")}:{reference}"), ct);
        if (heldPayment.Status == "PendingResolution") return;
        if (heldPayment.Status is not ("Released" or "Expired")) throw new InvalidOperationException("Unexpected payment result");
        sale.Transition(payment?.Status == PaymentStatus.Cancelled ? Phase.Cancelled : Phase.Failed);
        await desk.Record(sale, null, sale.Status == Phase.Cancelled ? "OrderCancelled" : "PurchaseFailed", ct);
    }
}
