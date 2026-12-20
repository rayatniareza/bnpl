using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal interface IOrganizationsStore
{
    Task InitializeAsync(CancellationToken token);
    IQueryable<Organization> Organizations { get; }
    IQueryable<OrganizationAgreement> Agreements { get; }
    IQueryable<OrganizationProgram> Programs { get; }
    IQueryable<EmployeeMembership> Employees { get; }
    IQueryable<OrganizationHistory> History { get; }
    Task<T?> SingleAsync<T>(IQueryable<T> query, CancellationToken ct) where T : class;
    Task<T[]> ListAsync<T>(IQueryable<T> query, CancellationToken ct);
    Task<bool> AnyAsync<T>(IQueryable<T> query, CancellationToken ct);
    Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken ct);
    Task LockOrganizationAsync(Guid id, CancellationToken ct);
    Task LockRegistrationAsync(string nationalIdentifier, CancellationToken ct);
    Task<long> NextNumberAsync(CancellationToken ct);
    void Stage(OrganizationRecord entity);
    void Record(OrganizationHistory entry);
    Task<int> SaveChangesAsync(CancellationToken ct);
}
