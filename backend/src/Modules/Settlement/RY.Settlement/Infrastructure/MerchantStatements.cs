using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Merchants.Contracts;
using RY.Settlement.Application;
using RY.Settlement.Contracts;
using RY.Settlement.Domain;

namespace RY.Settlement.Infrastructure;

internal sealed class MerchantStatements(SettlementDbContext db, IMerchantSales sales) : IMerchantStatements
{
    private const int Size = 50;
    private static string Rial(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static MerchantBatch View(PayoutBatch batch) => new(batch.Id, batch.Status, Rial(batch.AmountRial), batch.CreatedAtUtc);

    private async Task Authorize(Guid actor, Guid merchant, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new SettlementError("settlement.page", 400);
        if (await sales.ScopeAsync(actor, merchant, ct) is not { BranchId: null })
            throw new SettlementError("settlement.forbidden", 403);
    }

    public async Task<MerchantBatchPage> List(Guid actor, Guid merchant, int page, CancellationToken ct)
    {
        await Authorize(actor, merchant, page, ct);
        var rows = await db.Set<PayoutBatch>().AsNoTracking().Where(x => x.MerchantId == merchant)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * Size).Take(Size + 1).ToArrayAsync(ct);
        return new(rows.Take(Size).Select(View).ToArray(), rows.Length > Size);
    }

    public async Task<MerchantBatchDetail> Detail(Guid actor, Guid merchant, Guid id, int page, CancellationToken ct)
    {
        await Authorize(actor, merchant, page, ct);
        var batch = await db.Set<PayoutBatch>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.MerchantId == merchant, ct)
            ?? throw new SettlementError("settlement.not_found", 404);
        var rows = await (from line in db.Set<PayoutItem>().AsNoTracking()
                          join payable in db.Payables.AsNoTracking() on line.OrderId equals payable.OrderId
                          where line.BatchId == batch.Id && payable.MerchantId == merchant
                          orderby line.OrderId
                          select new { line.OrderId, payable.Gross, payable.Commission, line.AmountRial })
            .Skip((page - 1) * Size).Take(Size + 1).ToArrayAsync(ct);
        return new(View(batch), rows.Take(Size).Select(x => new MerchantBatchLine(x.OrderId, Rial(x.Gross), Rial(x.Commission), Rial(x.AmountRial))).ToArray(), rows.Length > Size);
    }
}
