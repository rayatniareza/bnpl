using System.Globalization;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Collections.Application;
using RY.Collections.Domain;
using RY.Lending.Contracts;
using RY.Notifications.Contracts;

namespace RY.Collections.Infrastructure;

internal sealed class CollectionDesk(CollectionsDbContext db, IDuePrincipalQuery principal, INotificationPublisher notices,
    IAuditWriter audit, TimeProvider clock, IHostEnvironment env) : ICollectionDesk
{
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);
    private static string Bucket(int days) => days switch { <= 0 => "Current", <= 7 => "B1", <= 30 => "B2", <= 60 => "B3", <= 90 => "B4", _ => "B5" };

    public async Task<CaseView[]> List(int page, CancellationToken ct)
    {
        if (page is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(page));
        var rows = await db.Set<CollectionCase>().AsNoTracking().OrderBy(x => x.ClearedAtUtc != null).ThenBy(x => x.DueDate)
            .ThenBy(x => x.InstallmentId).Skip((page - 1) * 50).Take(50).ToArrayAsync(ct);
        var observed = (await principal.FindAsync(rows.Select(x => x.InstallmentId).ToArray(), ct)).ToDictionary(x => x.InstallmentId);
        var today = Today;
        return rows.Where(x => observed.ContainsKey(x.InstallmentId)).Select(x =>
        {
            var remaining = observed[x.InstallmentId].RemainingRial;
            var days = remaining > 0 ? Math.Max(0, today.DayNumber - x.DueDate.DayNumber) : 0;
            return new CaseView(x.InstallmentId, x.LoanId, x.CustomerId, x.DueDate, days, Bucket(days),
                remaining.ToString(CultureInfo.InvariantCulture), remaining == 0, x.OfficerId, x.FollowUp, x.PromisedOn);
        }).ToArray();
    }

    public Task<ContactView[]> History(Guid installment, CancellationToken ct) => db.Set<Contact>().AsNoTracking()
        .Where(x => x.InstallmentId == installment).OrderByDescending(x => x.AtUtc).ThenBy(x => x.Id).Take(100)
        .Select(x => new ContactView(x.Id, x.Actor, x.Note, x.AtUtc)).ToArrayAsync(ct);

    public async Task<bool> Update(Guid installment, Guid actor, CaseUpdate update, CancellationToken ct)
    {
        if (!env.IsDevelopment() || Transaction.Current is null || actor == Guid.Empty || update.OfficerId == Guid.Empty ||
            string.IsNullOrWhiteSpace(update.Note) || update.Note.Length > 500) return false;
        var row = await db.Set<CollectionCase>().FromSqlInterpolated($"select * from collections.cases where installment_id={installment} for update")
            .SingleOrDefaultAsync(ct);
        if (row is null || row.ClearedAtUtc.HasValue ||
            (await principal.FindAsync([installment], ct)).SingleOrDefault() is not { RemainingRial: > 0 }) return false;
        (row.OfficerId, row.FollowUp, row.PromisedOn) = (update.OfficerId, update.FollowUp, update.PromisedOn);
        db.Add(new Contact(Guid.NewGuid(), installment, actor, update.Note.Trim(), clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Collections", "CaseUpdated", "Installment", installment, actorId: actor);
        return true;
    }

    internal async Task<(Guid Due, Guid Open)> Process(Guid dueCursor, Guid openCursor, CancellationToken ct)
    {
        if (!env.IsDevelopment()) throw new InvalidOperationException("Development collections only");
        using var tx = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) }, TransactionScopeAsyncFlowOption.Enabled);
        var date = Today;
        var now = clock.GetUtcNow();
        var due = await principal.ScanAsync(date, dueCursor, ct);
        foreach (var part in due)
        {
            if (part.DueDate < date)
            {
                var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    insert into collections.cases (installment_id,customer_id,loan_id,due_date,opened_at_utc)
                    values ({part.InstallmentId},{part.CustomerId},{part.LoanId},{part.DueDate},{now})
                    on conflict (installment_id) do nothing
                    """, ct);
                if (inserted > 0) await audit.WriteAsync("Collections", "CaseOpened", "Installment", part.InstallmentId);
            }
            await notices.PublishAsync(NoticeAudience.Customer, part.CustomerId,
                part.DueDate < date ? NoticeKind.InstallmentOverdue : NoticeKind.InstallmentDue, part.InstallmentId, ct);
        }
        var open = await db.Set<CollectionCase>().AsNoTracking()
            .Where(x => x.ClearedAtUtc == null && x.InstallmentId.CompareTo(openCursor) > 0)
            .OrderBy(x => x.InstallmentId).Select(x => x.InstallmentId).Take(100).ToArrayAsync(ct);
        foreach (var part in (await principal.FindAsync(open, ct)).Where(x => x.RemainingRial == 0))
        {
            var cleared = await db.Set<CollectionCase>().Where(x => x.InstallmentId == part.InstallmentId && x.ClearedAtUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.ClearedAtUtc, now), ct);
            if (cleared > 0) await audit.WriteAsync("Collections", "CaseResolved", "Installment", part.InstallmentId);
        }
        tx.Complete();
        return (due.Length < 100 ? Guid.Empty : due[^1].InstallmentId, open.Length < 100 ? Guid.Empty : open[^1]);
    }
}
