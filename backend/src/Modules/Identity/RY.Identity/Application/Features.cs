using RY.Identity.Contracts;

namespace RY.Identity.Application;

internal sealed record Outcome(object? Data = null, int Status = 200, string? Code = null, int? Retry = null)
{
    internal static Outcome Invalid(string code) => new(null, 400, code);
    internal static Outcome Forbidden => new(null, 403, "identity.forbidden");
    internal static Outcome Missing => new(null, 404, "identity.not_found");
    internal static Outcome Conflict => new(null, 409, "identity.conflict");
    internal static Outcome RateLimit(string code, double seconds) => new(null, 429, code, Math.Max(1, (int)Math.Ceiling(seconds)));
}

internal sealed record Client(string Source, string Device, string MaskedIp, Guid? Previous);
internal sealed record Me(Guid Id, string? Username, string? Mobile, string[] Roles, string[] Permissions,
    Guid SessionId, DateTimeOffset ExpiresAt, bool MustChangePassword);
internal sealed record OtpRequest(string? Mobile);
internal sealed record Resend(Guid ChallengeId);
internal sealed record Verify(Guid ChallengeId, string? Code);
internal sealed record Login(string? Username, string? Password);
internal sealed record ChangePassword(string? CurrentPassword, string? NewPassword);

internal interface IAuthentication
{
    Task<Outcome> IssueAsync(string? mobile, Guid? previous, Client client, CancellationToken ct);
    Task<Outcome> VerifyAsync(Verify input, Client client, CancellationToken ct);
    Task<Outcome> LoginAsync(string scheme, Login input, Client client, CancellationToken ct);
    Task<Outcome> ChangeAsync(string scheme, Me actor, ChangePassword input, Client client, CancellationToken ct);
    Task<SessionView[]> SessionsAsync(string scheme, Me actor, CancellationToken ct);
    Task<Outcome> LogoutAsync(string scheme, Me actor, Guid? id, CancellationToken ct);
}

internal sealed record CreateUser(string? Username, string? DisplayName, string? Password, string[]? Roles);
internal sealed record EditUser(string? Version, string? DisplayName, string[]? Roles, string? Reason);
internal sealed record EditRole(string? Name, string[]? Permissions, string? Version);
internal sealed record Listing(int Page, int PageSize, string? Search, string? Sort, string? Direction, bool? Suspended)
{
    public bool Valid => Page is >= 1 and <= 100000 && PageSize is >= 1 and <= 100 && Search?.Length is not > 100 &&
        Direction is null or "asc" or "desc";
    public int Offset => (Page - 1) * PageSize;
    public Outcome Result(object items, int total) => new(new { items, total, Page, PageSize });
}

internal interface IAdministration
{
    Task<Outcome> UsersAsync(Listing query, CancellationToken ct);
    Task<Outcome> UserAsync(Guid id, CancellationToken ct);
    Task<Outcome> CreateAsync(Me actor, CreateUser input, CancellationToken ct);
    Task<Outcome> EditAsync(Me actor, Guid id, string permission, EditUser input, CancellationToken ct);
    Task<Outcome> RolesAsync(Listing query, CancellationToken ct);
    Task<Outcome> RoleAsync(Me actor, Guid? id, EditRole input, CancellationToken ct);
    Task<Outcome> SessionsAsync(Me actor, Guid id, bool revoke, CancellationToken ct);
}
