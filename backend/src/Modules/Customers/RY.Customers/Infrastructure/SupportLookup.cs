using Microsoft.EntityFrameworkCore;
using RY.Customers.Application;
using RY.Customers.Contracts;
using RY.Customers.Domain;

namespace RY.Customers.Infrastructure;

internal sealed class SupportLookup(CustomersDbContext db) : ICustomerSupportLookup
{
    public Task<CustomerSupportProfile?> FindAsync(Guid authorizedCustomerId, CancellationToken ct) =>
        Find(db.Set<Customer>().Where(c => c.Id == authorizedCustomerId), ct);

    public async Task<VerifiedCustomerSupportItem?> FindVerifiedAsync(Guid authorizedCustomerId, CancellationToken ct)
    {
        var row = await db.Set<Customer>().Where(c => c.Id == authorizedCustomerId &&
            c.KycStatus == Verification.Approved && c.VerifiedNationalId != null)
            .Select(c => new { c.Id, c.CustomerNumber, c.Mobile }).SingleOrDefaultAsync(ct);
        return row is null ? null : new(row.Id, row.CustomerNumber, CustomerView.MaskMobile(row.Mobile));
    }

    public Task<CustomerSupportProfile?> FindByMobileAsync(string canonicalMobile, Guid[] authorizedCustomerIds, CancellationToken ct) =>
        authorizedCustomerIds.Length is < 1 or > 100 ? Task.FromResult<CustomerSupportProfile?>(null) :
            Find(db.Set<Customer>().Where(c => c.Mobile == canonicalMobile && authorizedCustomerIds.Contains(c.Id)), ct);

    private static async Task<CustomerSupportProfile?> Find(IQueryable<Customer> query, CancellationToken ct)
    {
        var row = await query.Select(c => new { c.Id, c.CustomerNumber, c.Person.FirstName, c.Person.LastName,
            c.Mobile, c.Status, c.KycStatus, c.CreatedAt }).SingleOrDefaultAsync(ct);
        return row is null ? null : new(row.Id, row.CustomerNumber, row.FirstName, row.LastName,
            CustomerView.MaskMobile(row.Mobile), row.Status.ToString(), row.KycStatus.ToString(), row.CreatedAt);
    }
}
