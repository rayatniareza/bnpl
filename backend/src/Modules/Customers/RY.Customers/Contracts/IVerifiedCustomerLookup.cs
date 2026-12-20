namespace RY.Customers.Contracts;

/// <summary>Internal-module identity evidence. Never serialize this data into browser responses or logs.</summary>
public interface IVerifiedCustomerLookup
{
    Task<VerifiedCustomerIdentity?> GetByIdentityAsync(Guid identityId, CancellationToken ct);
    /// <summary>Locks the customer row until the current local transaction completes.</summary>
    Task<VerifiedCustomerIdentity?> GetForConfirmationAsync(Guid identityId, CancellationToken ct);
    Task<VerifiedIdentityMatch> MatchAsync(string canonicalMobile, string canonicalNationalId, CancellationToken ct);
}

public sealed class VerifiedCustomerIdentity(Guid customerId, string mobile, string nationalId)
{
    public Guid CustomerId { get; } = customerId;
    public string Mobile { get; } = mobile;
    public string NationalId { get; } = nationalId;
}

public enum VerifiedIdentityMatch { NotFound, Exact, Conflict }
