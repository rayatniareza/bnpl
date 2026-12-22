using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RY.Credit.Contracts;
using RY.Customers.Contracts;
using RY.Merchants.Contracts;
using RY.Orders.Application;
using RY.Orders.Contracts;
using RY.Orders.Domain;
using RY.Payments.Contracts;
using RY.Products.Contracts;

namespace RY.Orders.Infrastructure;

internal sealed class Checkout(OrdersDbContext db, SalesDesk desk, ICustomerCreditLookup customers,
    IMerchantSales sales, IMerchantQueries merchants, ICreditFacilityQuery facilities,
    IProductCatalogQuery catalog, IPurchaseBreakdown pricing, IProductEligibilityService eligibility,
    IPaymentOperations payments, ICreditReservationService reservations, RY.Lending.Contracts.IInstallmentSchedule schedule, TimeProvider clock) : ICheckout
{
    private static string Text(long amount) => amount.ToString(CultureInfo.InvariantCulture);
    private static OrderError Missing() => new("checkout.not_found", 404);

    private async Task<List<(CheckoutOption Option, ProductTerms Terms)>> Options(Purchase order, Guid customer, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var result = new List<(CheckoutOption, ProductTerms)>();
        var merchant = await merchants.GetMerchantSummary(order.MerchantId, ct);
        if (merchant is null || (await sales.QuoteAsync(order.MerchantId, order.BranchId, order.TerminalId,
            SalesDesk.BusinessDate(now), order.GrossRial, ct))?.Agreement.ContractId != order.AgreementId) return result;
        foreach (var f in await facilities.ListAsync(customer, ct))
        {
            if (f.Status != "Active" || await catalog.GetVersionAsync(f.ProductVersionId, ct) is not { } terms) continue;
            if (!eligibility.Evaluate(terms, new(f.FacilityType, now, true, f.OrganizationId.HasValue, f.OrganizationProgramId,
                order.MerchantId, true, merchant.CategoryId, order.GrossRial, f.ExpiresAtUtc)).Eligible) continue;
            try
            {
                var price = pricing.Calculate(terms, order.GrossRial);
                if (price.Financed > long.Parse(f.SpendableRial, CultureInfo.InvariantCulture)) continue;
                result.Add((new(f.Id, terms.VersionId, terms.DisplayName, f.SpendableRial, Text(price.Initial), Text(price.Financed),
                    price.Future.Select(Text).ToArray(), schedule.Calculate(terms, order.GrossRial, SalesDesk.BusinessDate(now))
                        .Where(x => !x.Checkout).Select(x => x.DueDate).ToArray()), terms));
            }
            catch (ArgumentOutOfRangeException) { continue; } // An installment would be zero.
        }
        return result;
    }

    public async Task<CheckoutView> Handle(Guid actor, CheckoutCommand input, CancellationToken ct)
    {
        if (input.Token is not { Length: 64 } || !input.Token.All(char.IsAsciiHexDigit)) throw Missing();
        var hash = SalesDesk.Hash(input.Token);
        var profile = await customers.GetForIdentityAsync(actor, ct) ?? throw Missing();
        var customer = profile.CustomerId;
        var sale = await db.Orders.FromSqlInterpolated($"SELECT * FROM orders.purchases WHERE token_hash={hash} FOR UPDATE")
            .SingleOrDefaultAsync(ct) ?? throw Missing();
        if (sale.CustomerId.HasValue && sale.CustomerId != customer) throw Missing();
        var now = clock.GetUtcNow();
        var expired = sale.ExpiresAtUtc <= now;
        var eligible = profile.Status == "Active" && profile.HasApprovedVerification;
        var options = sale.Status == Phase.AwaitingCustomer && !expired && eligible ? await Options(sale, customer, ct) : [];
        switch (input.Action)
        {
            case "inspect": break;
            case "accept":
                if (!input.AcceptTerms || !eligible || expired) throw new OrderError("checkout.ineligible");
                if (sale.CustomerId == customer && sale.FacilityId == input.FacilityId && sale.ProductVersionId == input.ProductVersionId &&
                    sale.Status is Phase.CheckoutStarted or Phase.AwaitingInitialPayment) break;
                var selected = options.SingleOrDefault(x => x.Option.FacilityId == input.FacilityId && x.Option.ProductVersionId == input.ProductVersionId);
                if (selected.Option is null) throw new OrderError("checkout.ineligible");
                sale.Accept(customer, selected.Option.FacilityId, selected.Terms.VersionId, JsonSerializer.Serialize(selected.Terms), now);
                await desk.Record(sale, actor, "CheckoutAccepted", ct);
                break;
            case "pay":
            case "cancel":
                if (sale.CustomerId != customer || sale.Status != Phase.AwaitingInitialPayment || sale.IntentId is not { } intent)
                    throw new OrderError("checkout.not_payable");
                var mode = input.Action == "cancel" ? Simulation.Cancel : input.Simulation switch
                {
                    "success" => Simulation.Success, "failure" => Simulation.Failure, "unknown" => Simulation.Unknown,
                    "delayed" => Simulation.DelayedSuccess, "timeout" => Simulation.Timeout,
                    _ => throw new OrderError("checkout.invalid_simulation", 400)
                };
                if (mode != Simulation.Cancel && (!eligible || expired)) throw new OrderError("checkout.expired");
                await reservations.ProtectPaymentAsync(sale.ReservationId!.Value, customer, sale.Id, intent, ct);
                var payment = await payments.SimulateAsync(intent, mode, ct);
                sale.Transition(payment.Status == PaymentStatus.PendingResolution ? Phase.PendingResolution : Phase.ProcessingConfirmation);
                await desk.Record(sale, actor, "CheckoutPaymentAttempted", ct);
                break;
            default: throw new OrderError("checkout.invalid_command", 400);
        }
        return new(sale.Number, sale.MerchantName, Text(sale.GrossRial), expired && sale.Status == Phase.AwaitingCustomer ? "Expired" : sale.Status.ToString(),
            sale.ExpiresAtUtc, sale.ImmediateRial?.ToString(CultureInfo.InvariantCulture), sale.PrincipalRial?.ToString(CultureInfo.InvariantCulture),
            sale.Status == Phase.AwaitingCustomer ? options.Select(x => x.Option).ToArray() : []);
    }
}
