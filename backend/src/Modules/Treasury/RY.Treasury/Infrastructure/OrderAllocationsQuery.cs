using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Treasury.Application;
using RY.Treasury.Contracts;
using RY.Treasury.Domain;

namespace RY.Treasury.Infrastructure;

internal sealed class OrderAllocationsQuery(TreasuryDbContext db) : IOrderAllocationsQuery
{
    private const int PageSize = 50;

    public async Task<OrderAllocationsPage> ListAsync(Guid orderId, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new TreasuryError("treasury.page", 400);

        var rows = await (from allocation in db.Set<Allocation>().AsNoTracking()
            where allocation.OrderId == orderId
            join source in db.Set<FundingSource>().AsNoTracking() on allocation.SourceId equals source.Id
            orderby allocation.SourceId
            select new { allocation.OrderId, allocation.SourceId, source.Code, source.Name, source.Type,
                source.AgreementReference, allocation.CreatedAtUtc, allocation.Amount })
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);

        return new(rows.Take(PageSize).Select(row => new OrderAllocationView(row.OrderId, row.SourceId, row.Code,
            row.Name, row.Type, row.AgreementReference, row.CreatedAtUtc,
            row.Amount.ToString(CultureInfo.InvariantCulture))).ToArray(), rows.Length > PageSize);
    }
}
