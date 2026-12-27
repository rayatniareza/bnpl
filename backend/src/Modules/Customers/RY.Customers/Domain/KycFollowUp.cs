namespace RY.Customers.Domain;

internal sealed class KycFollowUp
{
    private KycFollowUp() { }

    public KycFollowUp(KycApplication application, DateTimeOffset now)
    {
        ApplicationId = application.Id;
        CustomerId = application.CustomerId;
        Version = application.Version;
        CreatedAt = now;
    }

    public Guid TrackingReference { get; private set; } = Guid.NewGuid();
    public Guid ApplicationId { get; private set; }
    public Guid CustomerId { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool Resolve(DateTimeOffset now)
    {
        if (ResolvedAt != null) return false;
        ResolvedAt = now;
        return true;
    }
}
