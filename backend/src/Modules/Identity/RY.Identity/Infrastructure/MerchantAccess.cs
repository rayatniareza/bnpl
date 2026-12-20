using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RY.Audit.Contracts;
using RY.Identity.Contracts;

namespace RY.Identity.Infrastructure;

internal sealed class MerchantAccess(IdentityDbContext db, UserManager<Account> users, Sessions sessions,
    IAuditWriter audit, TimeProvider clock) : IMerchantAccess
{
    private IQueryable<Account> Accounts => db.Users.Where(u => u.Merchant && !u.Admin);

    public async Task<Guid> ProvisionAsync(string? username, string? temporaryPassword, CancellationToken ct)
    {
        if (!Administration.ValidName(username)) throw new MerchantAccessException("identity.invalid_user", 400);
        ValidatePasswordLength(temporaryPassword);
        // The global username index is shared with the existing admin directory.
        await db.LockAsync("directory", ct);
        if (await users.FindByNameAsync(username!) != null) throw new MerchantAccessException("identity.conflict", 409);
        var now = clock.GetUtcNow();
        var account = new Account { Id = Guid.NewGuid(), UserName = username, Merchant = true,
            MustChangePassword = true, CreatedAt = now, UpdatedAt = now };
        if (!(await users.CreateAsync(account, temporaryPassword!)).Succeeded)
            throw new MerchantAccessException("identity.password_invalid", 400);
        await audit.WriteAsync("Identity", "merchant.created", "User", account.Id);
        return account.Id;
    }

    public Task<MerchantAccount?> FindAsync(Guid identityId, CancellationToken ct) => Accounts.AsNoTracking()
        .Where(u => u.Id == identityId).Select(u => new MerchantAccount(u.Id, u.UserName!, u.Suspended, u.MustChangePassword))
        .SingleOrDefaultAsync(ct);

    private async Task<Account> LockAccountAsync(Guid identityId, CancellationToken ct)
    {
        if (!await db.LockMerchantAsync(identityId, ct)) throw new MerchantAccessException("identity.not_found", 404);
        return await Accounts.SingleAsync(u => u.Id == identityId, ct);
    }

    public async Task SetSuspendedAsync(Guid identityId, bool suspended, CancellationToken ct)
    {
        var account = await LockAccountAsync(identityId, ct);
        if (account.Suspended == suspended) return;
        account.Suspended = suspended;
        account.UpdatedAt = clock.GetUtcNow();
        account.ConcurrencyStamp = Guid.NewGuid().ToString();
        await db.SaveChangesAsync(ct);
        if (suspended) await RevokeSessionsAsync(identityId, "Suspended", ct);
        await audit.WriteAsync("Identity", suspended ? "merchant.suspended" : "merchant.activated", "User", identityId);
    }

    public async Task ResetPasswordAsync(Guid identityId, string? temporaryPassword, CancellationToken ct)
    {
        ValidatePasswordLength(temporaryPassword);
        var account = await LockAccountAsync(identityId, ct);
        var token = await users.GeneratePasswordResetTokenAsync(account);
        var reset = await users.ResetPasswordAsync(account, token, temporaryPassword!);
        if (!reset.Succeeded) throw new MerchantAccessException("identity.password_invalid", 400);
        account.MustChangePassword = true;
        account.AccessFailedCount = 0;
        account.LockoutEnd = null;
        account.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await RevokeSessionsAsync(identityId, "PasswordReset", ct);
        await audit.WriteAsync("Identity", "merchant.password_reset", "User", identityId);
    }

    private static void ValidatePasswordLength(string? password)
    {
        if (password is not { Length: > 0 and <= 256 }) throw new MerchantAccessException("identity.password_invalid", 400);
    }

    public Task<SessionView[]> SessionsAsync(Guid identityId, CancellationToken ct) =>
        sessions.ListAsync(identityId, "Merchant", null, ct);

    private Task<int> RevokeSessionsAsync(Guid identityId, string reason, CancellationToken ct) =>
        sessions.RevokeQueryAsync(db.Sessions.Where(s => s.UserId == identityId && s.Scheme == "Merchant"), reason, ct);

    public async Task RevokeAsync(Guid identityId, CancellationToken ct)
    {
        if (!await db.LockMerchantAsync(identityId, ct)) throw new MerchantAccessException("identity.not_found", 404);
        await RevokeSessionsAsync(identityId, "AdminRevoked", ct);
        await audit.WriteAsync("Identity", "merchant.sessions_revoked", "User", identityId);
    }
}
