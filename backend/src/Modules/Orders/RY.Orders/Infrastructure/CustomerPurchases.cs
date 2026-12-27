using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Customers.Contracts;
using RY.Orders.Application;
using RY.Orders.Contracts;
using RY.Orders.Domain;
using RY.Payments.Contracts;

namespace RY.Orders.Infrastructure;

internal sealed class CustomerPurchases(OrdersDbContext db, ICustomerCreditLookup customers, IPaymentOperations payments) : ICustomerPurchases
{
    private const int PageSize = 25;

    private async Task<IQueryable<Purchase>> Query(Guid identity, CancellationToken ct)
    {
        var owner = (await customers.GetForIdentityAsync(identity, ct))?.CustomerId
            ?? throw new OrderError("order.customer_not_found", 404);
        return db.Orders.AsNoTracking().Where(p => p.CustomerId == owner && p.ConfirmedAtUtc != null);
    }

    public async Task<CustomerPurchasePage> List(Guid identity, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new OrderError("order.page", 400);
        var rows = await (await Query(identity, ct)).OrderByDescending(p => p.Sequence)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(rows.Take(PageSize).Select(View).ToArray(), rows.Length > PageSize);
    }

    public async Task<CustomerPurchase?> Find(Guid identity, Guid id, CancellationToken ct) =>
        await (await Query(identity, ct)).SingleOrDefaultAsync(p => p.Id == id, ct) is { } row ? View(row) : null;

    public async Task<CustomerPurchaseReceipt?> Receipt(Guid identity, Guid id, CancellationToken ct)
    {
        var row = await (await Query(identity, ct)).SingleOrDefaultAsync(p => p.Id == id, ct);
        if (row is not { IntentId: { } intent, ReservationId: { } reservation, ConfirmedAtUtc: { } confirmed }) return null;
        var payment = await payments.FindAsync(intent, ct);
        if (payment is not { Purpose: PaymentPurpose.PurchaseInitialPayment, Status: PaymentStatus.Succeeded,
            EvidenceId: not null, ProviderReference: { Length: > 0 } reference } || payment.BusinessId != reservation ||
            payment.PartyId != row.CustomerId || payment.AmountRial != row.ImmediateRial) return null;
        return new(row.Number, payment.AmountRial.ToString(CultureInfo.InvariantCulture), "IRR", reference, confirmed);
    }

    private static CustomerPurchase View(Purchase row) => new(row.Id, row.Number, row.Reference, row.MerchantName, row.Description,
        row.GrossRial.ToString(CultureInfo.InvariantCulture), row.ImmediateRial!.Value.ToString(CultureInfo.InvariantCulture),
        row.PrincipalRial!.Value.ToString(CultureInfo.InvariantCulture), "IRR", row.Status.ToString(),
        row.ConfirmedAtUtc!.Value, row.ContractId!.Value, row.FacilityId!.Value, row.IntentId);
}
