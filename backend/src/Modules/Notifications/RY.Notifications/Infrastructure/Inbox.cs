using System.Transactions;
using Microsoft.EntityFrameworkCore;
using RY.Notifications.Application;
using RY.Notifications.Contracts;
using RY.Notifications.Domain;

namespace RY.Notifications.Infrastructure;

internal sealed class Inbox(NotificationsDbContext db, TimeProvider clock) : IInbox, INotificationPublisher
{
    public async Task PublishAsync(NoticeAudience audience, Guid recipient, NoticeKind kind, Guid reference, CancellationToken ct)
    {
        if (Transaction.Current is null || recipient == Guid.Empty || reference == Guid.Empty || !Enum.IsDefined(audience) || !Enum.IsDefined(kind))
            throw new InvalidOperationException("Notification requires a valid recipient, event and ambient transaction");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            insert into notifications.inbox (id,audience,recipient,kind,reference,created_at_utc)
            values ({Guid.NewGuid()},{audience.ToString()},{recipient},{kind.ToString()},{reference},{clock.GetUtcNow()})
            on conflict (audience,recipient,kind,reference) do nothing
            """, ct);
    }

    public async Task<InboxItem[]> List(NoticeAudience audience, Guid recipient, CancellationToken ct) =>
        (await db.Set<Notice>().AsNoTracking().Where(x => x.Audience == audience && x.Recipient == recipient)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100).ToArrayAsync(ct))
            .Select(x => new InboxItem(x.Id, x.Kind.ToString(), x.Reference, x.CreatedAtUtc, x.ReadAtUtc)).ToArray();

    public async Task<bool> MarkRead(NoticeAudience audience, Guid recipient, Guid id, CancellationToken ct) =>
        await db.Set<Notice>().Where(x => x.Audience == audience && x.Recipient == recipient && x.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.ReadAtUtc, x => x.ReadAtUtc ?? clock.GetUtcNow()), ct) == 1;
}
