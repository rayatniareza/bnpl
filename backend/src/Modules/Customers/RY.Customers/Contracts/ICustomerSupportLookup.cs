namespace RY.Customers.Contracts;

/// <summary>Masked support projection. The caller must enforce operator permissions and supply its authorized customer scope.</summary>
public interface ICustomerSupportLookup
{
    Task<CustomerSupportProfile?> FindAsync(Guid authorizedCustomerId, CancellationToken ct);
    Task<CustomerSupportProfile?> FindByMobileAsync(string canonicalMobile, Guid[] authorizedCustomerIds, CancellationToken ct);
    Task<VerifiedCustomerSupportItem?> FindVerifiedAsync(Guid authorizedCustomerId, CancellationToken ct);
}

public sealed record VerifiedCustomerSupportItem(Guid Id, string CustomerNumber, string MaskedMobile);

public sealed record CustomerSupportProfile(Guid Id, string CustomerNumber, string? FirstName, string? LastName,
    string MaskedMobile, string Status, string KycStatus, DateTimeOffset CreatedAt);
