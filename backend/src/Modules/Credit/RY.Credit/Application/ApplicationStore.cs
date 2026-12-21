using RY.Credit.Domain;

namespace RY.Credit.Application;

internal interface IApplicationStore
{
    IQueryable<CreditApplication> Applications { get; }
    Task<CreditApplication?> FindAsync(Guid id, Guid? customerId, bool forUpdate, CancellationToken ct);
    Task<T[]> ListAsync<T>(IQueryable<T> query, CancellationToken ct);
    Task<int> CountAsync(IQueryable<CreditApplication> query, CancellationToken ct);
    Task<string> NextNumberAsync(CancellationToken ct);
    void Add(CreditApplication application);
    Task SaveAsync(CancellationToken ct);
}
