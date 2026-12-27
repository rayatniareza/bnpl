using RY.Notifications.Contracts;

namespace RY.Notifications.Application;

internal sealed record InboxItem(Guid Id, string Kind, Guid Reference, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReadAtUtc);
internal interface IInbox
{
    Task<InboxItem[]> List(NoticeAudience audience, Guid recipient, CancellationToken ct);
    Task<bool> MarkRead(NoticeAudience audience, Guid recipient, Guid id, CancellationToken ct);
}
