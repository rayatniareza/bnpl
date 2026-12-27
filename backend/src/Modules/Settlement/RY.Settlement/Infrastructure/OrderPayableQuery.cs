using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Settlement.Application;

namespace RY.Settlement.Infrastructure;

internal sealed class OrderPayableQuery(SettlementDbContext db) : IOrderPayableQuery
{
    public async Task<OrderPayableView?> FindAsync(Guid orderId, CancellationToken ct)
    {
        var row = await db.Payables.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == orderId, ct);
        return row is null ? null : new(row.OrderId, row.MerchantId, row.BranchId, row.AgreementId, row.JournalId,
            row.EligibleOn, row.Held, row.BatchId, Rial(row.Gross), Rial(row.Commission), Rial(row.Net),
            Rial(row.Adjusted), Rial(row.Remaining), Rial(row.Paid), Rial(row.Receivable));
    }

    private static string Rial(long amount) => amount.ToString(CultureInfo.InvariantCulture);
}
