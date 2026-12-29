using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RY.Audit.Contracts;
using RY.Identity.Application;
using RY.Identity.Contracts;
using RY.Identity.Domain;

namespace RY.Identity.Infrastructure;

internal sealed class SessionSettings
{
    public int CustomerIdleMinutes { get; set; } = 60;
    public int CustomerAbsoluteMinutes { get; set; } = 1440;
    public int AdminIdleMinutes { get; set; } = 15;
    public int AdminAbsoluteMinutes { get; set; } = 480;
    public int MerchantIdleMinutes { get; set; } = 15;
    public int MerchantAbsoluteMinutes { get; set; } = 480;
    internal TimeSpan Idle(string scheme) => TimeSpan.FromMinutes(scheme switch
    {
        "Admin" => AdminIdleMinutes, "Merchant" => MerchantIdleMinutes, _ => CustomerIdleMinutes
    });
    internal TimeSpan Lifetime(string scheme) => TimeSpan.FromMinutes(scheme switch
    {
        "Admin" => AdminAbsoluteMinutes, "Merchant" => MerchantAbsoluteMinutes, _ => CustomerAbsoluteMinutes
    });
    internal bool Valid => new[] { CustomerIdleMinutes, CustomerAbsoluteMinutes, AdminIdleMinutes, AdminAbsoluteMinutes,
        MerchantIdleMinutes, MerchantAbsoluteMinutes }.All(m => m is > 0 and <= 43200);
}

internal sealed class Sessions(IdentityDbContext db, TimeProvider clock, IOptions<SessionSettings> settings,
    IAuditWriter audit) : ICustomerAccess, IStaffEligibility
{
    internal IQueryable<Role> Roles(Guid id) => from role in db.Roles.AsNoTracking()
        join member in db.UserRoles on role.Id equals member.RoleId where member.UserId == id select role;

    public async Task<bool> HasGrantAsync(Guid staffId, string permission, CancellationToken ct) =>
        staffId != Guid.Empty && Permissions.All.Contains(permission) && await StaffWithGrant([staffId], permission).AnyAsync(ct);

    public Task<Guid[]> FilterByGrantAsync(Guid[] candidateIds, string permission, CancellationToken ct) =>
        candidateIds.Length is < 1 or > IStaffEligibility.MaximumCandidates || !Permissions.All.Contains(permission)
            ? Task.FromResult(Array.Empty<Guid>()) : StaffWithGrant(candidateIds, permission).OrderBy(id => id).ToArrayAsync(ct);

    internal IQueryable<Guid> StaffWithGrant(Guid[] candidateIds, string permission) =>
        (from user in db.Users.AsNoTracking()
         join member in db.UserRoles on user.Id equals member.UserId
         join role in db.Roles on member.RoleId equals role.Id
         where user.Id != Guid.Empty && candidateIds.Contains(user.Id) && user.Admin && !user.Merchant &&
             !user.Suspended && !user.MustChangePassword && (role.System && role.Name == Permissions.Root || role.Permissions.Contains(permission))
         select user.Id).Distinct();

    private async Task<Me> DescribeAsync(Account user, Session session, CancellationToken ct)
    {
        Role[] roles = user.Admin ? await Roles(user.Id).OrderBy(r => r.Name).ToArrayAsync(ct) : [];
        string[] permissions = user.MustChangePassword ? [] : roles.SelectMany(r => r.Grants).Intersect(Permissions.All).ToArray();
        return new(user.Id, user.Admin || user.Merchant ? user.UserName : null, user.PhoneNumber, roles.Select(r => r.Name!).ToArray(),
            permissions, session.Id, session.ExpiresAt, user.MustChangePassword);
    }

    internal async Task<Me> StartAsync(Account user, Client client, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var scheme = user.Scheme;
        if (client.Previous is Guid previous)
            await RevokeQueryAsync(db.Sessions.Where(s => s.Id == previous && s.Scheme == scheme), "Renewed", ct);
        var session = new Session { Scheme = scheme, UserId = user.Id, CreatedAt = now, LastSeenAt = now,
            ExpiresAt = now + settings.Value.Lifetime(scheme), IpAddress = client.MaskedIp, Device = client.Device };
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Identity", "session.created", "Session", session.Id, actorId: user.Id);
        return await DescribeAsync(user, session, ct);
    }

    internal async Task<Me?> ValidateAsync(Guid id, Guid sid, string scheme, bool touch, CancellationToken ct)
    {
        var admin = scheme == "Admin";
        var merchant = scheme == "Merchant";
        var row = await (from s in db.Sessions.AsNoTracking() join u in db.Users.AsNoTracking() on s.UserId equals u.Id
            where s.Id == sid && s.UserId == id && s.Scheme == scheme && u.Admin == admin && u.Merchant == merchant && !u.Suspended
            select new { User = u, Session = s }).SingleOrDefaultAsync(ct);
        var now = clock.GetUtcNow();
        if (row == null || !row.Session.Active(now, settings.Value.Idle(scheme))) return null;
        if (touch && now - row.Session.LastSeenAt > TimeSpan.FromSeconds(15))
        {
            await db.Sessions.Where(s => s.Id == sid && s.RevokedAt == null && s.LastSeenAt < now)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeenAt, now), ct);
        }
        return await DescribeAsync(row.User, row.Session, ct);
    }

    internal Task<SessionView[]> ListAsync(Guid id, string scheme, Guid? current, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - settings.Value.Idle(scheme);
        return db.Sessions.Where(s => s.UserId == id && s.Scheme == scheme && s.RevokedAt == null &&
                s.ExpiresAt > now && s.LastSeenAt > cutoff).OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(s => new SessionView(s.Id, s.CreatedAt, s.LastSeenAt, s.ExpiresAt, s.Id == current, s.Device, s.IpAddress))
            .ToArrayAsync(ct);
    }

    internal Task<int> RevokeQueryAsync(IQueryable<Session> query, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return query.Where(s => s.RevokedAt == null && s.ExpiresAt > now).ExecuteUpdateAsync(set => set
            .SetProperty(s => s.RevokedAt, now).SetProperty(s => s.RevocationReason, reason), ct);
    }

    public Task<SessionView[]> SessionsAsync(Guid identityId, CancellationToken ct) => ListAsync(identityId, "Customer", null, ct);

    public async Task RevokeAsync(Guid identityId, CancellationToken ct)
    {
        await RevokeQueryAsync(db.Sessions.Where(s => s.UserId == identityId && s.Scheme == "Customer"), "AdminRevoked", ct);
        await audit.WriteAsync("Identity", "customer.sessions_revoked", "User", identityId);
    }

    public async Task SetSuspendedAsync(Guid identityId, bool suspended, CancellationToken ct)
    {
        var mobile = await db.Users.Where(u => u.Id == identityId && !u.Admin && !u.Merchant).Select(u => u.PhoneNumber).SingleAsync(ct);
        await db.LockAsync("mobile:" + mobile, ct);
        var user = await db.Users.SingleAsync(u => u.Id == identityId && !u.Admin && !u.Merchant, ct);
        user.Suspended = suspended;
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        user.UpdatedAt = clock.GetUtcNow();
        foreach (var item in await db.Challenges.Where(c => c.Mobile == mobile && (c.ClosedAt == null || c.PendingSubmission)).ToArrayAsync(ct))
            item.Close(user.UpdatedAt);
        await db.SaveChangesAsync(ct);
        if (suspended) await RevokeAsync(identityId, ct);
        await audit.WriteAsync("Identity", suspended ? "customer.suspended" : "customer.activated", "User", identityId);
    }
}

internal sealed class SessionEvents(Sessions sessions, IdentityDbContext db) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var scheme = context.Scheme.Name;
        var request = context.HttpContext.Request;
        var ct = context.HttpContext.RequestAborted;
        // Check the caller's current grants after any competing directory mutation commits.
        if (scheme == "Admin" && request.Method != "GET" &&
            (request.Path.StartsWithSegments("/api/v1/admin/users") || request.Path.StartsWithSegments("/api/v1/admin/roles") ||
             request.Path.StartsWithSegments("/api/v1/auth/admin/change-password")))
            await db.LockAsync("directory", ct);
        if (!Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ||
            !Guid.TryParse(context.Principal?.FindFirstValue("sid"), out var sid))
        {
            context.RejectPrincipal();
            return;
        }
        var merchantAuthMutation = scheme == "Merchant" && !HttpMethods.IsGet(request.Method) &&
            request.Path.StartsWithSegments("/api/v1/auth/merchant");
        var merchantLogin = merchantAuthMutation && request.Path.StartsWithSegments("/api/v1/auth/merchant/login");
        var otpSend = scheme == "Customer" && HttpMethods.IsPost(request.Method) &&
            (request.Path.StartsWithSegments("/api/v1/auth/customer/otp/request") ||
             request.Path.StartsWithSegments("/api/v1/auth/customer/otp/resend"));
        // Keep account locks ahead of session row writes when changing password or revoking sessions.
        if ((merchantAuthMutation && !merchantLogin && !await db.LockMerchantAsync(id, ct)) ||
            await sessions.ValidateAsync(id, sid, scheme, touch: !merchantLogin && !otpSend, ct) is not { } me)
        {
            context.RejectPrincipal();
            return;
        }
        var identity = new ClaimsIdentity(scheme);
        identity.AddClaim(new(ClaimTypes.NameIdentifier, id.ToString()));
        identity.AddClaim(new("sid", sid.ToString()));
        if (!me.MustChangePassword) identity.AddClaim(new("ready", scheme));
        foreach (var permission in me.Permissions) identity.AddClaim(new("permission", permission));
        context.ReplacePrincipal(new ClaimsPrincipal(identity));
        context.HttpContext.Items[scheme] = me;
    }

    public override Task RedirectToLogin(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = 401;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = 403;
        return Task.CompletedTask;
    }
}
