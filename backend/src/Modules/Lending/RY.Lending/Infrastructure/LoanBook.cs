using System.Globalization;
using System.Text.Json;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Credit.Contracts;
using RY.Lending.Contracts;
using RY.Lending.Domain;

namespace RY.Lending.Infrastructure;

internal sealed class LoanBook(LendingDbContext db, IInstallmentSchedule schedule, TimeProvider clock,
    IAuditWriter audit, IHostEnvironment environment, Repayments repayments, ICreditRestorationService credit) : ILoanBook, IDuePrincipalQuery
{
    public Task<decimal> OutstandingTotalAsync(CancellationToken ct) =>
        db.Loans.SumAsync(x => (decimal)x.Financed - x.Repaid - x.Refunded, ct);

    private IQueryable<DuePrincipal> Principal(IQueryable<Installment> installments) => from part in installments
        join loan in db.Loans.AsNoTracking() on part.LoanId equals loan.Id
        select new DuePrincipal(part.Id, loan.CustomerId, loan.Id, part.Due, part.Original - part.Paid - part.Reduction);

    public async Task<DuePrincipal[]> ScanAsync(DateOnly date, Guid cursor, CancellationToken ct) => (await Principal(db.Set<Installment>().AsNoTracking()
        .Where(x => !x.Checkout && x.Id.CompareTo(cursor) > 0 && x.Due <= date && x.Original - x.Paid - x.Reduction > 0)
        .OrderBy(x => x.Id).Take(100)).ToArrayAsync(ct)).OrderBy(x => x.InstallmentId).ToArray();

    public Task<DuePrincipal[]> FindAsync(Guid[] installmentIds, CancellationToken ct) => Principal(db.Set<Installment>().AsNoTracking()
        .Where(x => installmentIds.Contains(x.Id))).ToArrayAsync(ct);

    public async Task<long> ReduceForRefundAsync(Guid loanId, Guid refundId, long grossRefund, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || Transaction.Current is null || loanId == Guid.Empty || refundId == Guid.Empty || grossRefund <= 0)
            throw new LendingError("lending.invalid_refund");
        await repayments.Lock(loanId, ct);
        if (await db.Set<PrincipalCorrection>().FindAsync([refundId], ct) is { } prior)
            return prior.LoanId == loanId && prior.GrossRefund == grossRefund ? prior.Principal : throw new LendingError("lending.refund_conflict");
        var loan = await db.Loans.Include(l => l.Parts).SingleAsync(l => l.Id == loanId, ct);
        if (await db.Set<Repayment>().AnyAsync(r => r.LoanId == loanId && r.Status == "Pending", ct))
            throw new LendingError("lending.pending_repayment");
        var principal = Math.Min(loan.Outstanding, grossRefund);
        var now = clock.GetUtcNow();
        if (principal > 0) db.AddRange(loan.Allocate(refundId, principal, true, now));
        db.Add(new PrincipalCorrection(refundId, loanId, grossRefund, principal, now));
        await db.SaveChangesAsync(ct);
        if (principal > 0) await credit.ReverseDrawAsync(new(loan.DrawId, loan.CustomerId, principal,
            refundId.ToString("N"), $"refund:{refundId:N}"), ct);
        return principal;
    }

    public async Task<Guid> OpenAsync(LoanOpening opening, CancellationToken ct)
    {
        if (!environment.IsDevelopment() || Transaction.Current is null || opening.PrincipalRial <= 0 ||
            new[] { opening.OrderId, opening.CustomerId, opening.MerchantId, opening.FacilityId, opening.DrawId, opening.Terms.VersionId }.Contains(Guid.Empty))
            throw new LendingError("lending.invalid_opening");
        var snapshot = JsonSerializer.Serialize(opening);
        await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({"ry.loan:" + opening.OrderId},0))", ct);
        var prior = await db.Loans.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == opening.OrderId, ct);
        if (prior is not null) return prior.Snapshot == snapshot ? prior.Id : throw new LendingError("lending.conflicting_contract");
        var amounts = schedule.Calculate(opening.Terms, opening.GrossRial, opening.AccountingDate);
        if (amounts.Where(p => !p.Checkout).Sum(p => p.AmountRial) != opening.PrincipalRial)
            throw new LendingError("lending.principal_mismatch");
        var loan = new Loan
        {
            OrderId = opening.OrderId, CustomerId = opening.CustomerId, MerchantId = opening.MerchantId,
            FacilityId = opening.FacilityId, DrawId = opening.DrawId, OrganizationId = opening.OrganizationId,
            ProductVersionId = opening.Terms.VersionId, Snapshot = snapshot, Gross = opening.GrossRial,
            Financed = opening.PrincipalRial, Initial = opening.GrossRial - opening.PrincipalRial,
            CreatedAtUtc = clock.GetUtcNow(), Maturity = amounts[^1].DueDate
        };
        foreach (var part in amounts)
        {
            var installment = new Installment { LoanId = loan.Id, Number = part.Number, Due = part.DueDate,
                Original = part.AmountRial, Checkout = part.Checkout };
            if (part.Checkout) installment.Apply(part.AmountRial, false, loan.CreatedAtUtc);
            loan.Parts.Add(installment);
        }
        db.Loans.Add(loan);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Lending", "ContractOpened", "Loan", loan.Id);
        return loan.Id;
    }

    private static string Text(long amount) => amount.ToString(CultureInfo.InvariantCulture);

    public async Task<LoanSummary[]> ListAsync(Guid? customerId, Guid? id, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new LendingError("lending.invalid_page", 400);
        var query = db.Loans.AsNoTracking();
        if (customerId.HasValue) query = query.Where(x => x.CustomerId == customerId);
        if (id.HasValue) query = query.Where(x => x.Id == id);
        var rows = await query.OrderByDescending(x => x.Sequence).Skip(50 * (page - 1)).Take(50).Include(x => x.Parts).ToListAsync(ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
        return rows.Select(l => new LoanSummary(l.Id, $"RY-LN-{l.Sequence:D8}", l.OrderId, l.CustomerId, l.MerchantId, l.FacilityId,
            l.DrawId, Text(l.Gross), Text(l.Initial), Text(l.Financed), Text(l.Outstanding), Text(l.Repaid), Text(l.Refunded),
            l.Status(today), l.Maturity, l.Parts.OrderBy(p => p.Number).Select(p => new InstallmentSummary(p.Id, p.Number, p.Due,
                Text(p.Original), Text(p.Paid), Text(p.Reduction), Text(p.Remaining), p.Checkout,
                p.Remaining == 0 ? 0 : Math.Max(0, today.DayNumber - p.Due.DayNumber), p.Status(today))).ToArray())).ToArray();
    }
}
