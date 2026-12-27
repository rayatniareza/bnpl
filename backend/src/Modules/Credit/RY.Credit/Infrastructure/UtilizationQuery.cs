using Microsoft.EntityFrameworkCore;
using RY.Credit.Contracts;

namespace RY.Credit.Infrastructure;

internal sealed class UtilizationQuery(CreditDbContext db) : ICreditUtilizationQuery
{
    public Task<decimal> TotalUtilizedAsync(CancellationToken ct) => db.Facilities.SumAsync(x => (decimal)x.UtilizedAmountRial, ct);
}
