using System.Security.Cryptography;
using System.Transactions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RY.Audit.Contracts;
using RY.Identity.Application;
using RY.Identity.Contracts;
using RY.Identity.Domain;

namespace RY.Identity.Infrastructure;

internal sealed class OtpSettings
{
    public int Length { get; set; } = 6;
    public int ExpirySeconds { get; set; } = 120;
    public int CooldownSeconds { get; set; } = 60;
    public int MaxAttempts { get; set; } = 5;
    public int WindowMinutes { get; set; } = 15;
    public int MaxRequests { get; set; } = 5;
    public int MaxPerIp { get; set; } = 60;
    public int MaxPerHour { get; set; } = 5;
    public int MaxGlobalPerHour { get; set; } = 100;
    internal bool Valid => Length is >= 6 and <= 10 && ExpirySeconds is >= 1 and <= 600 &&
        CooldownSeconds is >= 1 and <= 600 && MaxAttempts is >= 1 and <= 10 && WindowMinutes is >= 1 and <= 1440 &&
        MaxRequests is >= 1 and <= 100 && MaxPerIp is >= 1 and <= 10000 &&
        MaxPerHour is >= 1 and <= 100 && MaxGlobalPerHour is >= 1 and <= 10000;
}

internal sealed class DevelopmentInbox(IHostEnvironment env, IConfiguration config, IDataProtectionProvider protection,
    IdentityDbContext db, TimeProvider clock, IOptions<SmsSettings> sms)
{
    internal bool Enabled => env.IsDevelopment() && config.GetValue<bool>("DevelopmentAuth:Enabled");
    internal bool OtpEnabled => Enabled && !sms.Value.IsReal;
    private IDataProtector For(Guid id) => protection.CreateProtector("RY.Identity.DevelopmentInbox.v1", id.ToString("N"));

    internal void RequireEnabled()
    {
        if (!Enabled) throw new InvalidOperationException("Development authentication is disabled.");
    }

    internal string Deliver(Guid id, string code)
    {
        RequireMock();
        return For(id).Protect(code);
    }

    internal async Task<string?> ReadAsync(Guid id, CancellationToken ct)
    {
        RequireMock();
        var now = clock.GetUtcNow();
        var ciphertext = await db.Challenges.Where(c => c.Id == id && c.ClosedAt == null && c.ExpiresAt > now)
            .Select(c => c.Delivery).SingleOrDefaultAsync(ct);
        return ciphertext == null ? null : For(id).Unprotect(ciphertext);
    }

    private void RequireMock()
    {
        if (!OtpEnabled) throw new InvalidOperationException("Mock OTP is disabled.");
    }
}

internal sealed class Authentication(IdentityDbContext db, UserManager<Account> users, Sessions sessions,
    IAuditWriter audit, ICustomerProvisioner customers, DevelopmentInbox inbox, IOptions<OtpSettings> otp,
    IDataProtectionProvider protection, TimeProvider clock, IConfiguration configuration, IOptions<SmsSettings> sms,
    SmsIr smsIr, ILogger<Authentication> logger) : IAuthentication
{
    private readonly IDataProtector keys = protection.CreateProtector("RY.Identity.OtpKeys.v1");
    private static readonly Outcome Unavailable = new(null, 503, "otp.unavailable");
    private static readonly Outcome Invalid = Outcome.Invalid("otp.invalid");
    private bool OtpEnabled => sms.Value.IsReal || inbox.OtpEnabled;

    private static TransactionScope BeginSend() => new(TransactionScopeOption.Required,
        new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(15) },
        TransactionScopeAsyncFlowOption.Enabled);

    public async Task<Outcome> IssueAsync(string? mobile, Guid? previous, Client client, CancellationToken ct)
    {
        if (!OtpEnabled) return Unavailable;
        var real = sms.Value.IsReal;
        var options = otp.Value;
        Challenge challenge;
        var code = RandomNumberGenerator.GetString("0123456789", options.Length);
        using (var reservation = BeginSend())
        {
            var (outcome, reserved) = await ReserveAsync(mobile, previous, client, code, real, options, ct);
            reservation.Complete();
            if (outcome != null) return outcome;
            challenge = reserved!;
        }

        if (real)
        {
            // A failed or uncertain send stays closed and still consumes the reserved budget. No replay of the POST.
            var receipt = await smsIr.SubmitAsync(challenge.Mobile, OtpText.Format(code, options.ExpirySeconds), ct);
            logger.Log(receipt.Status == SmsSubmission.Accepted ? LogLevel.Information : LogLevel.Warning,
                "SMS.ir OTP submission {Submission} for challenge {ChallengeId}; HTTP {HttpStatus}, SMS.ir status {ProviderStatus}, pack {PackId}, message {MessageId}",
                receipt.Status, challenge.Id, receipt.HttpStatus, receipt.AppStatus, receipt.PackId, receipt.MessageId);
            using var activation = BeginSend();
            await db.LockAsync("mobile:" + challenge.Mobile, ct);
            var latest = await db.Challenges.Where(c => c.Mobile == challenge.Mobile).OrderByDescending(c => c.CreatedAt)
                .Select(c => new { c.Id, c.PendingSubmission }).FirstAsync(ct);
            if (latest.Id != challenge.Id || !latest.PendingSubmission) return Unavailable;
            var finishedAt = clock.GetUtcNow();
            var accepted = receipt.Status == SmsSubmission.Accepted && challenge.ExpiresAt > finishedAt;
            if (accepted) challenge.ActivateSubmission();
            else challenge.Close(finishedAt);
            await db.SaveChangesAsync(ct);
            if (accepted) await audit.WriteAsync("Identity", "otp.submitted", "Challenge", challenge.Id);
            activation.Complete();
            if (!accepted) return Unavailable with { Retry = options.CooldownSeconds };
        }

        return new(new { challengeId = challenge.Id, challenge.ExpiresAt, resendAfterSeconds = options.CooldownSeconds,
            codeLength = options.Length, mockDelivery = !real });
    }

    private async Task<(Outcome? Outcome, Challenge? Challenge)> ReserveAsync(string? mobile, Guid? previous, Client client,
        string code, bool real, OtpSettings options, CancellationToken ct)
    {
        var canonical = previous == null ? IranianMobile.Normalize(mobile) : await db.Challenges
            .Where(c => c.Id == previous).Select(c => c.Mobile).SingleOrDefaultAsync(ct);
        if (canonical == null) return (previous == null ? Outcome.Invalid("mobile.invalid") : Invalid, null);
        await db.LockAsync("otp:send-budget", ct);
        await db.LockAsync("otp:" + client.Source, ct);
        await db.LockAsync("mobile:" + canonical, ct);
        var now = clock.GetUtcNow();
        var latest = await db.Challenges.Where(c => c.Mobile == canonical).OrderByDescending(c => c.CreatedAt).FirstOrDefaultAsync(ct);
        if (previous != null && (previous != latest?.Id || latest?.ConsumedAt != null)) return (Invalid, null);
        var retryAt = latest?.CreatedAt.AddSeconds(options.CooldownSeconds) ?? now;
        async Task CheckAsync(IQueryable<Challenge> rows, int limit, int minutes)
        {
            var cutoff = now.AddMinutes(-minutes);
            var oldest = await rows.Where(c => c.CreatedAt > cutoff).OrderByDescending(c => c.CreatedAt).Skip(limit - 1)
                .Select(c => (DateTimeOffset?)c.CreatedAt).FirstOrDefaultAsync(ct);
            if (oldest?.AddMinutes(minutes) > retryAt) retryAt = oldest.Value.AddMinutes(minutes);
        }
        var forMobile = db.Challenges.Where(c => c.Mobile == canonical);
        await CheckAsync(forMobile, options.MaxRequests, options.WindowMinutes);
        await CheckAsync(forMobile, options.MaxPerHour, 60);
        await CheckAsync(db.Challenges.Where(c => c.Source == client.Source), options.MaxPerIp, options.WindowMinutes);
        await CheckAsync(db.Challenges, options.MaxGlobalPerHour, 60);
        if (retryAt > now)
        {
            await audit.WriteAsync("Identity", "otp.rate_limited", "Challenge", latest?.Id ?? Guid.Empty, "Denied");
            return (Outcome.RateLimit("otp.rate_limited", (retryAt - now).TotalSeconds), null);
        }
        if (latest is { ClosedAt: null } or { PendingSubmission: true })
        {
            latest.Close(now);
            await db.SaveChangesAsync(ct);
        }
        var key = RandomNumberGenerator.GetBytes(32);
        var challenge = new Challenge { Mobile = canonical, Source = client.Source, CreatedAt = now,
            ExpiresAt = now.AddSeconds(options.ExpirySeconds), WrappedKey = keys.Protect(key) };
        challenge.Issue(code, key, real ? null : inbox.Deliver(challenge.Id, code));
        if (real) challenge.ReserveSubmission();
        db.Challenges.Add(challenge);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Identity", previous == null ? "otp.requested" : "otp.resent", "Challenge", challenge.Id);
        return (null, challenge);
    }

    public async Task<Outcome> VerifyAsync(Verify input, Client client, CancellationToken ct)
    {
        if (!OtpEnabled) return Unavailable;
        var mobile = await db.Challenges.Where(c => c.Id == input.ChallengeId).Select(c => c.Mobile).SingleOrDefaultAsync(ct);
        if (mobile == null) return Invalid;
        await db.LockAsync("mobile:" + mobile, ct);
        var item = await db.Challenges.SingleAsync(c => c.Id == input.ChallengeId, ct);
        if (item.ClosedAt != null || (item.Delivery == null) != sms.Value.IsReal) return Invalid;
        var now = clock.GetUtcNow();
        var code = input.Code is { Length: <= 10 } ? IranianMobile.Digits(input.Code) : "";
        var error = item.Verify(code, keys.Unprotect(item.WrappedKey), now, otp.Value.MaxAttempts);
        await db.SaveChangesAsync(ct);
        if (error != null)
        {
            await audit.WriteAsync("Identity", "otp.failed", "Challenge", item.Id, "Failure", error);
            return error == "otp.rate_limited" ? Outcome.RateLimit(error,
                (item.CreatedAt.AddSeconds(otp.Value.CooldownSeconds) - now).TotalSeconds) : Outcome.Invalid(error);
        }
        var account = await db.Users.SingleOrDefaultAsync(u => u.PhoneNumber == mobile && !u.Admin && !u.Merchant, ct);
        if (account == null)
        {
            var id = Guid.NewGuid();
            account = new Account { Id = id, UserName = $"customer-{id:N}", PhoneNumber = mobile,
                PhoneNumberConfirmed = true, CreatedAt = now, UpdatedAt = now };
            if (!(await users.CreateAsync(account)).Succeeded) throw new InvalidOperationException("Customer creation failed.");
            // Provision exactly once in the registration transaction. Returning customers must not
            // acquire a profile lock while holding the mobile lock used by suspension.
            await customers.EnsureAsync(account.Id, mobile, ct);
            await audit.WriteAsync("Identity", "customer.registered", "User", id, actorId: id);
        }
        if (account.Suspended)
        {
            await audit.WriteAsync("Identity", "customer.login", "User", account.Id, "Denied", "suspended");
            return Invalid;
        }
        await audit.WriteAsync("Identity", "otp.verified", "Challenge", item.Id, actorId: account.Id);
        await audit.WriteAsync("Identity", "customer.login", "User", account.Id, actorId: account.Id);
        return new(await sessions.StartAsync(account, client, ct));
    }

    private static string LoginSource(string scheme, Client client) => scheme == "Merchant" ? "merchant:" + client.Source : client.Source;

    private static string ContextKey(string scheme) => scheme.ToLowerInvariant();

    private IQueryable<Account> PasswordAccounts(string scheme) => scheme switch
    {
        "Admin" => db.Users.Where(u => u.Admin && !u.Merchant),
        "Merchant" => db.Users.Where(u => u.Merchant && !u.Admin),
        _ => throw new ArgumentOutOfRangeException(nameof(scheme))
    };

    private async Task<Outcome> FailureAsync(string scheme, Account? account, Client client, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (account != null && !account.Suspended && !(account.LockoutEnd > now))
        {
            account.AccessFailedCount++;
            if (account.AccessFailedCount >= users.Options.Lockout.MaxFailedAccessAttempts)
            {
                account.LockoutEnd = now + users.Options.Lockout.DefaultLockoutTimeSpan;
                account.AccessFailedCount = 0;
                await audit.WriteAsync("Identity", $"{ContextKey(scheme)}.locked", "User", account.Id, "Denied");
            }
            account.UpdatedAt = now;
        }
        db.Add(new LoginFailure { Source = LoginSource(scheme, client), CreatedAt = now });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Identity", $"{ContextKey(scheme)}.login", "User", account?.Id ?? Guid.Empty, "Failure", "invalid_credentials");
        return new(null, 401, "auth.invalid_credentials");
    }

    public async Task<Outcome> LoginAsync(string scheme, Login input, Client client, CancellationToken ct)
    {
        var source = LoginSource(scheme, client);
        await db.LockAsync("login:" + source, ct);
        var cutoff = clock.GetUtcNow().AddMinutes(-15);
        var max = Math.Clamp(configuration.GetValue("Identity:Login:MaxFailuresPerIp", 50), 1, 1000);
        if (await db.Set<LoginFailure>().CountAsync(x => x.Source == source && x.CreatedAt > cutoff, ct) >= max)
            return Outcome.RateLimit("auth.rate_limited", 900);
        var name = users.NormalizeName(input.Username is { Length: <= 64 } ? input.Username.Trim() : "");
        await db.LockAsync(ContextKey(scheme) + ":" + name, ct);
        var account = await PasswordAccounts(scheme).SingleOrDefaultAsync(u => u.NormalizedUserName == name, ct);
        if (account == null || account.Suspended || account.LockoutEnd > clock.GetUtcNow() || input.Password is not { Length: > 0 and <= 256 })
        {
            users.PasswordHasher.HashPassword(new Account(), "timing-placeholder");
            return await FailureAsync(scheme, account, client, ct);
        }
        if (!await users.CheckPasswordAsync(account, input.Password)) return await FailureAsync(scheme, account, client, ct);
        account.AccessFailedCount = 0;
        account.LockoutEnd = null;
        account.UpdatedAt = clock.GetUtcNow();
        await audit.WriteAsync("Identity", $"{ContextKey(scheme)}.login", "User", account.Id, actorId: account.Id);
        return new(await sessions.StartAsync(account, client, ct));
    }

    public async Task<Outcome> ChangeAsync(string scheme, Me actor, ChangePassword input, Client client, CancellationToken ct)
    {
        await db.LockAsync(ContextKey(scheme) + ":" + users.NormalizeName(actor.Username), ct);
        var account = await PasswordAccounts(scheme).SingleAsync(u => u.Id == actor.Id, ct);
        if (account.Suspended || account.LockoutEnd > clock.GetUtcNow() || input.CurrentPassword is not { Length: > 0 and <= 256 } ||
            !await users.CheckPasswordAsync(account, input.CurrentPassword)) return await FailureAsync(scheme, account, client, ct);
        if (input.NewPassword is not { Length: > 0 and <= 256 } || input.CurrentPassword == input.NewPassword)
            return Outcome.Invalid("identity.password_invalid");
        if (!(await users.ChangePasswordAsync(account, input.CurrentPassword, input.NewPassword)).Succeeded)
            return Outcome.Invalid("identity.password_invalid");
        account.MustChangePassword = false;
        account.AccessFailedCount = 0;
        account.LockoutEnd = null;
        account.UpdatedAt = clock.GetUtcNow();
        await sessions.RevokeQueryAsync(db.Sessions.Where(s => s.UserId == actor.Id && s.Scheme == scheme), "PasswordChanged", ct);
        await audit.WriteAsync("Identity", $"{ContextKey(scheme)}.password_changed", "User", actor.Id);
        return new(await sessions.StartAsync(account, client, ct));
    }

    public Task<SessionView[]> SessionsAsync(string scheme, Me actor, CancellationToken ct) =>
        sessions.ListAsync(actor.Id, scheme, actor.SessionId, ct);

    public async Task<Outcome> LogoutAsync(string scheme, Me actor, Guid? id, CancellationToken ct)
    {
        var query = db.Sessions.Where(s => s.UserId == actor.Id && s.Scheme == scheme);
        if (id != null) query = query.Where(s => s.Id == id);
        if (await sessions.RevokeQueryAsync(query, id == null ? "LogoutAll" : "Logout", ct) == 0 && id != null)
            return Outcome.Missing;
        await audit.WriteAsync("Identity", id == null ? "session.logout_all" : "session.revoked",
            id == null ? "User" : "Session", id ?? actor.Id);
        return new(null, 204);
    }
}
