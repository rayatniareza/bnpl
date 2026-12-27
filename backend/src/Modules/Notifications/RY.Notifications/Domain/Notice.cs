using RY.Notifications.Contracts;

namespace RY.Notifications.Domain;

internal sealed class Notice
{
    public Guid Id { get; init; }
    public NoticeAudience Audience { get; init; }
    public Guid Recipient { get; init; }
    public NoticeKind Kind { get; init; }
    public Guid Reference { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? ReadAtUtc { get; set; }
}
