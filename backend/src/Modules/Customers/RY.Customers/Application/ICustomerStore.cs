using RY.Customers.Domain;

namespace RY.Customers.Application;

internal interface ICustomerStore
{
    Task InitializeAsync(CancellationToken cancellationToken);
    Task<CustomerLink?> LinkAsync(Guid identityId, CancellationToken ct);
    Task<Customer?> FindAsync(CustomerKey key, bool writing, CancellationToken ct);
    Task<Customer> CreateAsync(Guid identityId, string mobile, DateTimeOffset now, CancellationToken ct);
    Task<bool> TakenAsync(Guid customerId, string nationalId, CancellationToken ct);
    Task SaveAsync(CustomerActivity activity, CancellationToken ct);
    Task<Page<CustomerView>> CustomersAsync(Filters f, CancellationToken ct);
    Task<Page<KycView>> QueueAsync(Filters f, CancellationToken ct);
    Task<Page<ActivityView>> ActivityAsync(Guid id, Filters f, bool sensitive, CancellationToken ct);
    Task<Metrics> MetricsAsync(DateTimeOffset midnight, CancellationToken ct);
    Task<FollowUpView[]> CustomerFollowUpsAsync(Guid customerId, Guid? currentApplicationId, CancellationToken ct);
    Task<FollowUpView[]> FollowUpsAsync(Guid customerId, Guid applicationId, CancellationToken ct);
    Task<KycFollowUp?> FollowUpForUpdateAsync(Guid customerId, Guid applicationId, Guid trackingReference, CancellationToken ct);
    Task<bool> TryCreateFollowUpAsync(KycFollowUp request, CancellationToken ct);
}

internal readonly record struct CustomerKey(Guid? CustomerId = null, Guid? IdentityId = null,
    Guid? ApplicationId = null, Guid? DocumentId = null);

internal sealed record CustomerLink(Guid Id, string Mobile);
