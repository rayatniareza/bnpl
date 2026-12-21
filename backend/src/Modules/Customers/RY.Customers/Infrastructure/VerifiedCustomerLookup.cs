using System.Transactions;
using Microsoft.EntityFrameworkCore;
using RY.Customers.Contracts;
using RY.Customers.Domain;

namespace RY.Customers.Infrastructure;

internal sealed class VerifiedCustomerLookup(CustomersDbContext db) : IVerifiedCustomerLookup, ICustomerCreditLookup
{
    private static IQueryable<CustomerCreditProfile> CreditProfile(IQueryable<Customer> query) => query.Select(x =>
        new CustomerCreditProfile(x.Id, x.CustomerNumber, x.Person.FirstName, x.Person.LastName, x.Status.ToString(),
            x.KycStatus.ToString(), x.KycStatus == Verification.Approved && x.VerifiedNationalId != null));

    public Task<CustomerCreditProfile?> GetForIdentityAsync(Guid identityId, CancellationToken ct) =>
        CreditProfile(db.Set<Customer>().AsNoTracking().Where(x => x.IdentityId == identityId)).SingleOrDefaultAsync(ct);

    public async Task<CustomerCreditProfile?> GetForCustomerAsync(Guid customerId, bool lockCurrent, CancellationToken ct)
    {
        if (lockCurrent)
        {
            if (Transaction.Current is null) throw new InvalidOperationException("Credit eligibility requires a local transaction.");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT id FROM customers.customers WHERE id = {customerId} FOR SHARE", ct);
        }
        return await CreditProfile(db.Set<Customer>().AsNoTracking().Where(x => x.Id == customerId)).SingleOrDefaultAsync(ct);
    }

    private IQueryable<Customer> Verified => db.Set<Customer>().AsNoTracking().Where(x =>
        x.Status == AccountStatus.Active && x.KycStatus == Verification.Approved && x.VerifiedNationalId != null);

    public Task<VerifiedCustomerIdentity?> GetByIdentityAsync(Guid identityId, CancellationToken ct) =>
        Verified.Where(x => x.IdentityId == identityId).Select(x =>
            new VerifiedCustomerIdentity(x.Id, x.Mobile, x.VerifiedNationalId!)).SingleOrDefaultAsync(ct);

    public async Task<VerifiedCustomerIdentity?> GetForConfirmationAsync(Guid identityId, CancellationToken ct)
    {
        if (Transaction.Current is null) throw new InvalidOperationException("Confirmation requires a local transaction.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM customers.customers WHERE identity_id = {identityId} FOR SHARE", ct);
        return await GetByIdentityAsync(identityId, ct);
    }

    public async Task<VerifiedIdentityMatch> MatchAsync(string canonicalMobile, string canonicalNationalId, CancellationToken ct)
    {
        var matches = await Verified.Where(x => x.Mobile == canonicalMobile || x.VerifiedNationalId == canonicalNationalId)
            .Select(x => new { x.Mobile, x.VerifiedNationalId }).Take(2).ToArrayAsync(ct);
        return matches.Length == 0 ? VerifiedIdentityMatch.NotFound :
            matches.Length == 1 && matches[0].Mobile == canonicalMobile && matches[0].VerifiedNationalId == canonicalNationalId
                ? VerifiedIdentityMatch.Exact : VerifiedIdentityMatch.Conflict;
    }
}
