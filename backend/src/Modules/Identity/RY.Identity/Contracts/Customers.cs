namespace RY.Identity.Contracts;

public interface ICustomerProvisioner
{
    Task<Guid> EnsureAsync(Guid identityId, string mobile, CancellationToken ct);
}

public interface ICustomerAccess
{
    Task SetSuspendedAsync(Guid identityId, bool suspended, CancellationToken ct);
    Task<SessionView[]> SessionsAsync(Guid identityId, CancellationToken ct);
    Task RevokeAsync(Guid identityId, CancellationToken ct);
}

public sealed record SessionView(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt, bool Current, string Device, string IpAddress);
