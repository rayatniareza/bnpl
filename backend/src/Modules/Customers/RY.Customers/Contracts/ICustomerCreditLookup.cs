namespace RY.Customers.Contracts;

public interface ICustomerCreditLookup
{
    Task<CustomerCreditProfile?> GetForIdentityAsync(Guid identityId, CancellationToken ct);
    Task<CustomerCreditProfile?> GetForCustomerAsync(Guid customerId, bool lockCurrent, CancellationToken ct);
}

// Current operational facts, not an external verification or a credit decision.
public sealed record CustomerCreditProfile(Guid CustomerId, string CustomerNumber, string? FirstName,
    string? LastName, string Status, string KycStatus, bool HasApprovedVerification);
