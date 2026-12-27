using Microsoft.EntityFrameworkCore;
using RY.Customers.Application;
using RY.Customers.Domain;

namespace RY.Customers.Infrastructure;

internal sealed partial class CustomersDbContext
{
    public async Task<Page<CustomerView>> CustomersAsync(Filters f, CancellationToken ct)
    {
        var query = Set<Customer>().AsNoTracking().Where(x => x.CreatedAt >= f.Start && x.CreatedAt < f.End);
        if (Enum.TryParse<AccountStatus>(f.Status, out var status)) query = query.Where(x => x.Status == status);
        if (Enum.TryParse<Verification>(f.KycStatus, out var kyc)) query = query.Where(x => x.KycStatus == kyc);
        if (f.Numeric)
        {
            var digits = f.Term.Replace(" ", "").TrimStart('+');
            var canonical = "+98" + (digits.StartsWith("0098") ? digits[4..] : digits.StartsWith("98") ? digits[2..] : digits.TrimStart('0'));
            query = query.Where(x => x.Mobile == canonical);
        }
        else if (f.Term.Length > 0)
        {
            var number = f.Term.ToUpperInvariant();
            query = query.Where(x => x.CustomerNumber.Contains(number) || (x.Person.FirstName + " " + x.Person.LastName).Contains(f.Term));
        }
        var ordered = (f.Sort, f.Asc) switch
        {
            ("status", true) => query.OrderBy(x => x.Status), ("status", false) => query.OrderByDescending(x => x.Status),
            ("customerNumber", true) => query.OrderBy(x => x.CustomerNumber),
            ("customerNumber", false) => query.OrderByDescending(x => x.CustomerNumber),
            (_, true) => query.OrderBy(x => x.CreatedAt), _ => query.OrderByDescending(x => x.CreatedAt)
        };
        var total = await query.CountAsync(ct);
        var rows = await ordered.ThenBy(x => x.Id).Skip(f.Offset).Take(f.Size).ToArrayAsync(ct);
        return new(rows.Select(x => CustomerView.For(x)).ToArray(), total, f.Number, f.Size);
    }

    public async Task<Page<KycView>> QueueAsync(Filters f, CancellationToken ct)
    {
        var query = from a in Set<KycApplication>().AsNoTracking()
                    join c in Set<Customer>().AsNoTracking() on a.CustomerId equals c.Id
                    where a.SubmittedAt >= f.Start && a.SubmittedAt < f.End
                    select new { a, c };
        if (Enum.TryParse<Verification>(f.Status ?? f.KycStatus, out var status)) query = query.Where(x => x.a.Status == status);
        if (f.AssignedReviewerId != null) query = query.Where(x => x.a.AssignedReviewerId == f.AssignedReviewerId);
        if (f.Term.Length > 0) query = query.Where(x => x.c.CustomerNumber.Contains(f.Term.ToUpperInvariant()));
        var ordered = (f.Sort, f.Asc) switch
        {
            ("status", true) => query.OrderBy(x => x.a.Status), ("status", false) => query.OrderByDescending(x => x.a.Status),
            (_, true) => query.OrderBy(x => x.a.SubmittedAt), _ => query.OrderByDescending(x => x.a.SubmittedAt)
        };
        var total = await query.CountAsync(ct);
        var rows = await ordered.ThenBy(x => x.a.Id).Skip(f.Offset).Take(f.Size).Select(x => new
        {
            x.a, x.c, HasOpenFollowUp = Set<KycFollowUp>().Any(followUp =>
                followUp.ApplicationId == x.a.Id && followUp.CustomerId == x.c.Id && followUp.ResolvedAt == null)
        }).ToArrayAsync(ct);
        return new(rows.Select(x => KycView.For(x.c, x.a) with { HasOpenFollowUp = x.HasOpenFollowUp }).ToArray(), total, f.Number, f.Size);
    }

    public async Task<Page<ActivityView>> ActivityAsync(Guid id, Filters f, bool sensitive, CancellationToken ct)
    {
        var q = Set<CustomerActivity>().AsNoTracking().Where(x => x.CustomerId == id && x.OccurredAt >= f.Start && x.OccurredAt < f.End);
        if (f.Term.Length > 0) q = q.Where(x => x.Action.Contains(f.Term));
        var total = await q.CountAsync(ct);
        var ordered = f.Asc ? q.OrderBy(x => x.OccurredAt) : q.OrderByDescending(x => x.OccurredAt);
        var items = await ordered.ThenBy(x => x.Id).Skip(f.Offset).Take(f.Size)
            .Select(x => new ActivityView(x.Id, x.Action, x.OccurredAt, x.ActorId, x.PreviousStatus, x.Status, sensitive ? x.Reason : null))
            .ToArrayAsync(ct);
        return new(items, total, f.Number, f.Size);
    }

    public async Task<Metrics> MetricsAsync(DateTimeOffset midnight, CancellationToken ct) =>
        await Set<Customer>().GroupBy(x => 1).Select(g => new Metrics(g.Count(), g.Count(x => x.CreatedAt >= midnight),
            g.Count(x => x.KycStatus == Verification.Submitted || x.KycStatus == Verification.UnderReview),
            g.Count(x => x.KycStatus == Verification.Approved), g.Count(x => x.Status == AccountStatus.Suspended)))
            .SingleOrDefaultAsync(ct) ?? new(0, 0, 0, 0, 0);
}
