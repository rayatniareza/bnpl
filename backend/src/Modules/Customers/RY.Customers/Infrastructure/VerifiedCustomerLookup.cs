using System.Transactions;
using Microsoft.EntityFrameworkCore;
using RY.Customers.Contracts;
using RY.Customers.Domain;

namespace RY.Customers.Infrastructure;

internal sealed class VerifiedCustomerLookup(CustomersDbContext db) : IVerifiedCustomerLookup
{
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
