using System.Globalization;
using System.Text.Json;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Merchants.Contracts;
using RY.Settlement.Contracts;
using RY.Settlement.Domain;

namespace RY.Settlement.Infrastructure;

internal sealed class PayableBook(SettlementDbContext db, IMerchantSales sales, IAuditWriter audit, IHostEnvironment env) : IMerchantPayables
{
    public async Task AccrueAsync(SaleAccrual sale, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || sale.Agreement.MerchantId != sale.MerchantId ||
            sale.JournalId == Guid.Empty || sale.OrderId == Guid.Empty) throw new SettlementError("settlement.invalid_sale");
        var snapshot = JsonSerializer.Serialize(sale);
        if (await db.Payables.SingleOrDefaultAsync(x => x.OrderId == sale.OrderId, ct) is { } existing)
        {
            if (existing.Snapshot != snapshot) throw new SettlementError("settlement.sale_conflict");
            return;
        }
        var s = sale.Agreement.Settlement;
        db.Payables.Add(new Payable
        {
            OrderId = sale.OrderId, MerchantId = sale.MerchantId, BranchId = sale.BranchId, JournalId = sale.JournalId,
            AgreementId = sale.Agreement.ContractId, Snapshot = snapshot, Gross = sale.GrossRial, Commission = sale.CommissionRial,
            Net = sale.NetRial, Threshold = s.MinimumAmountRial,
            EligibleOn = Payable.Cutoff(sale.SaleDate, s.Frequency, s.DelayDays, s.DayOfWeek, s.DayOfMonth, s.CalendarPolicy)
        });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Settlement", "PayableAccrued", "Order", sale.OrderId);
    }

    private static string Rial(long n) => n.ToString(CultureInfo.InvariantCulture);
    public async Task<PayableView[]> ListAsync(Guid? actor, Guid? merchant, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new SettlementError("settlement.page", 400);
        var query = db.Payables.AsNoTracking();
        if (actor.HasValue)
        {
            if (merchant is null || await sales.ScopeAsync(actor.Value, merchant.Value, ct) is not { } scope)
                throw new SettlementError("settlement.forbidden", 403);
            if (scope.BranchId.HasValue) query = query.Where(x => x.BranchId == scope.BranchId);
        }
        if (merchant.HasValue) query = query.Where(x => x.MerchantId == merchant);
        var rows = await query.OrderByDescending(x => x.EligibleOn).ThenBy(x => x.OrderId).Skip((page - 1) * 50).Take(50).ToArrayAsync(ct);
        return rows.Select(x => new PayableView(x.OrderId, x.MerchantId, x.BranchId, x.JournalId, x.EligibleOn,
            Rial(x.Gross), Rial(x.Commission), Rial(x.Net), Rial(x.Remaining), Rial(x.Paid), Rial(x.Receivable), x.BatchId)).ToArray();
    }
}
