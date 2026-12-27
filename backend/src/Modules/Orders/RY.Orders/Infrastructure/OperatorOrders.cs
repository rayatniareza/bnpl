using Microsoft.EntityFrameworkCore;
using RY.Orders.Application;
using RY.Orders.Contracts;
using RY.Orders.Domain;

namespace RY.Orders.Infrastructure;

internal sealed class OperatorOrders(OrdersDbContext db, SalesDesk sales) : IOperatorOrders
{
    private const int PageSize = 25;

    public async Task<OperatorOrderPage> Recent(int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new OrderError("order.page", 400);
        var rows = await db.Orders.AsNoTracking().OrderByDescending(p => p.Sequence)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(rows.Take(PageSize).Select(p => sales.View(p, false)).ToArray(), rows.Length > PageSize);
    }

    public async Task<OperatorOrder?> Find(Guid id, CancellationToken ct)
    {
        var row = await db.Orders.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (row is null) return null;
        var history = await db.Set<Transition>().AsNoTracking().Where(p => p.OrderId == id)
            .OrderBy(p => p.Version).Select(p => new OperatorOrderEvent(p.Status, p.AtUtc)).ToArrayAsync(ct);
        return new(sales.View(row, false), row.MerchantId, row.FacilityId, row.ReservationId, row.DrawId, row.IntentId, history);
    }
}
