namespace RY.Identity.Contracts;

// Account-level operations only. The caller authorizes merchant and branch memberships separately.
public interface IMerchantAccess
{
    Task<Guid> ProvisionAsync(string? username, string? temporaryPassword, CancellationToken ct);
    Task<MerchantAccount?> FindAsync(Guid identityId, CancellationToken ct);
    Task SetSuspendedAsync(Guid identityId, bool suspended, CancellationToken ct);
    Task ResetPasswordAsync(Guid identityId, string? temporaryPassword, CancellationToken ct);
    Task RevokeAsync(Guid identityId, CancellationToken ct);
    Task<SessionView[]> SessionsAsync(Guid identityId, CancellationToken ct);
}

public sealed record MerchantAccount(Guid Id, string Username, bool Suspended, bool MustChangePassword);

public sealed class MerchantAccessException(string code, int status) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
