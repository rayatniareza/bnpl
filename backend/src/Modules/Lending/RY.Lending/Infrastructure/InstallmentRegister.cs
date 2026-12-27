using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RY.Lending.Application;
using RY.Lending.Contracts;
using RY.Lending.Domain;

namespace RY.Lending.Infrastructure;

internal sealed class InstallmentRegister(LendingDbContext db, TimeProvider clock) : IInstallmentRegister
{
    public async Task<InstallmentRegisterPage> List(int page, string? balance, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new LendingError("lending.invalid_page", 400);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
        var parts = db.Set<Installment>().AsNoTracking();
        parts = balance switch
        {
            null or "all" => parts,
            "open" => parts.Where(p => p.Original - p.Paid - p.Reduction > 0),
            "overdue" => parts.Where(p => p.Due < today && p.Original - p.Paid - p.Reduction > 0),
            "closed" => parts.Where(p => p.Original - p.Paid - p.Reduction == 0),
            _ => throw new LendingError("lending.invalid_filter", 400)
        };
        var rows = await (from part in parts
                          join loan in db.Loans.AsNoTracking() on part.LoanId equals loan.Id
                          orderby part.Due, part.Id
                          select new { Part = part, loan.OrderId })
            .Skip((page - 1) * 50).Take(51).ToArrayAsync(ct);
        static string Text(long amount) => amount.ToString(CultureInfo.InvariantCulture);
        return new(rows.Take(50).Select(row =>
        {
            var p = row.Part;
            return new RegisteredInstallment(p.LoanId, row.OrderId, new(p.Id, p.Number, p.Due,
                Text(p.Original), Text(p.Paid), Text(p.Reduction), Text(p.Remaining), p.Checkout,
                p.Remaining == 0 ? 0 : Math.Max(0, today.DayNumber - p.Due.DayNumber), p.Status(today)));
        }).ToArray(), rows.Length > 50);
    }
}
