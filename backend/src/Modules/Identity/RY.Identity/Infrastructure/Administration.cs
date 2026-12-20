using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RY.Audit.Contracts;
using RY.Identity.Application;
using RY.Identity.Domain;
using static RY.Identity.Domain.Permissions;

namespace RY.Identity.Infrastructure;

internal sealed class Administration(IdentityDbContext db, UserManager<Account> users, RoleManager<Role> roles,
    Sessions sessions, IAuditWriter audit, TimeProvider clock) : IAdministration
{
    internal static bool ValidName(string? value) => value is { Length: >= 3 and <= 64 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '@');

    private static bool ValidText(string? value, int max) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= max && !value.Any(char.IsControl);

    private static bool ValidRole(string? value) => ValidText(value, 64) && value == value!.Trim() &&
        value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' or '\u200c');

    private static object View(Account user, string[] names) => new
    {
        user.Id, username = user.UserName, user.DisplayName, user.Suspended, user.MustChangePassword,
        user.CreatedAt, roles = names, version = user.ConcurrencyStamp
    };

    private static object RoleView(Role role) => new
    {
        role.Id, role.Name, role.System, permissions = role.Grants, version = role.ConcurrencyStamp
    };

    public async Task<Outcome> UsersAsync(Listing query, CancellationToken ct)
    {
        if (!query.Valid || query.Sort is not (null or "username" or "createdAt" or "displayName"))
            return Outcome.Invalid("identity.invalid_query");
        var rows = db.Users.AsNoTracking().Where(u => u.Admin);
        if (query.Suspended != null) rows = rows.Where(u => u.Suspended == query.Suspended);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.ToUpperInvariant();
            rows = rows.Where(u => u.NormalizedUserName!.Contains(search) || u.DisplayName!.Contains(query.Search));
        }
        var total = await rows.CountAsync(ct);
        var desc = query.Direction == "desc";
        var sorted = query.Sort switch
        {
            "createdAt" => desc ? rows.OrderByDescending(u => u.CreatedAt) : rows.OrderBy(u => u.CreatedAt),
            "displayName" => desc ? rows.OrderByDescending(u => u.DisplayName) : rows.OrderBy(u => u.DisplayName),
            _ => desc ? rows.OrderByDescending(u => u.UserName) : rows.OrderBy(u => u.UserName)
        };
        var page = await sorted.ThenBy(u => u.Id).Skip(query.Offset).Take(query.PageSize).ToArrayAsync(ct);
        var ids = page.Select(u => u.Id).ToArray();
        var memberships = await (from m in db.UserRoles join r in db.Roles on m.RoleId equals r.Id
            where ids.Contains(m.UserId) orderby r.Name select new { m.UserId, r.Name }).ToArrayAsync(ct);
        var names = memberships.ToLookup(m => m.UserId, m => m.Name!);
        return query.Result(page.Select(u => View(u, names[u.Id].ToArray())), total);
    }

    public async Task<Outcome> UserAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Admin && u.Id == id, ct);
        return user == null ? Outcome.Missing : new(View(user, await sessions.Roles(id).OrderBy(r => r.Name).Select(r => r.Name!).ToArrayAsync(ct)));
    }

    private async Task<Role[]?> ResolveAsync(Me actor, string[]? names, CancellationToken ct)
    {
        if (names is not { Length: > 0 and <= 32 } || names.Any(n => !ValidRole(n))) return null;
        var selected = await db.Roles.Where(r => names.Contains(r.Name!)).ToArrayAsync(ct);
        return selected.Length == names.Length && MayDelegate(actor.Permissions, selected.SelectMany(r => r.Grants)) &&
            (!names.Contains(Root) || actor.Roles.Contains(Root)) ? selected : null;
    }

    private async Task<Account?> AddAsync(string username, string displayName, string password, Role[] selected, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var user = new Account { Id = Guid.NewGuid(), UserName = username, DisplayName = displayName.Trim(), Admin = true,
            MustChangePassword = true, CreatedAt = now, UpdatedAt = now };
        if (!(await users.CreateAsync(user, password)).Succeeded) return null;
        foreach (var role in selected) db.UserRoles.Add(new() { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Identity", "admin.created", "User", user.Id);
        await audit.WriteAsync("Identity", "admin.roles_assigned", "User", user.Id);
        return user;
    }

    internal async Task<Guid> SeedAsync(string username, string password, CancellationToken ct)
    {
        if (!ValidName(username) || password is not { Length: > 0 and <= 256 })
            throw new InvalidOperationException("Invalid credentials.");
        await db.LockAsync("directory", ct);
        foreach (var (name, permissions) in Defaults)
        {
            var existing = await roles.FindByNameAsync(name);
            if (existing is { System: true }) continue;
            var now = clock.GetUtcNow();
            var role = new Role { Id = Guid.NewGuid(), Name = name, Permissions = permissions, System = true,
                CreatedAt = now, UpdatedAt = now };
            if (existing != null || !(await roles.CreateAsync(role)).Succeeded)
                throw new InvalidOperationException("Role provisioning failed.");
            await audit.WriteAsync("Identity", "role.provisioned", "Role", role.Id);
        }
        if (await users.FindByNameAsync(username) is { } account)
        {
            if (!account.Admin || !await users.IsInRoleAsync(account, Root)) throw new InvalidOperationException("Username unavailable.");
            return account.Id;
        }
        var root = await roles.FindByNameAsync(Root);
        return (await AddAsync(username, username, password, [root!], ct))?.Id
            ?? throw new InvalidOperationException("Password does not meet requirements.");
    }

    public async Task<Outcome> CreateAsync(Me actor, CreateUser input, CancellationToken ct)
    {
        if (!ValidName(input.Username) || !ValidText(input.DisplayName, 100)) return Outcome.Invalid("identity.invalid_user");
        if (input.Password is not { Length: > 0 and <= 256 }) return Outcome.Invalid("identity.password_invalid");
        await db.LockAsync("directory", ct);
        var selected = await ResolveAsync(actor, input.Roles, ct);
        if (selected == null) return Outcome.Forbidden;
        if (await users.FindByNameAsync(input.Username!) != null) return Outcome.Conflict;
        var user = await AddAsync(input.Username!, input.DisplayName!, input.Password, selected, ct);
        return user == null ? Outcome.Invalid("identity.password_invalid") : new(View(user, input.Roles!));
    }

    private static bool MayManage(Me actor, Role[] current) =>
        MayDelegate(actor.Permissions, current.SelectMany(r => r.Grants)) &&
        (!current.Any(r => r.Name == Root) || actor.Roles.Contains(Root));

    public async Task<Outcome> EditAsync(Me actor, Guid id, string permission, EditUser input, CancellationToken ct)
    {
        await db.LockAsync("directory", ct);
        var name = await db.Users.Where(u => u.Admin && u.Id == id).Select(u => u.NormalizedUserName).SingleOrDefaultAsync(ct);
        if (name == null) return Outcome.Missing;
        await db.LockAsync("admin:" + name, ct);
        var user = await db.Users.SingleAsync(u => u.Admin && u.Id == id, ct);
        if (user.ConcurrencyStamp != input.Version) return Outcome.Conflict;
        var current = await sessions.Roles(id).ToArrayAsync(ct);
        if (!MayManage(actor, current)) return Outcome.Forbidden;
        var root = current.SingleOrDefault(r => r.Name == Root);
        if (root != null && !user.Suspended && (permission == UsersSuspend ||
            permission == ManageRoles && input.Roles?.Contains(Root) != true))
        {
            var count = await (from member in db.UserRoles join u in db.Users on member.UserId equals u.Id
                where member.RoleId == root.Id && u.Admin && !u.Suspended select u.Id).CountAsync(ct);
            if (RemovesLastRoot(true, false, count)) return new(null, 409, "identity.last_super_admin");
        }
        if (actor.Id == id && permission != UsersUpdate) return Outcome.Forbidden;
        switch (permission)
        {
            case UsersUpdate:
                if (!ValidText(input.DisplayName, 100)) return Outcome.Invalid("identity.invalid_user");
                user.DisplayName = input.DisplayName!.Trim();
                break;
            case ManageRoles:
                var selected = await ResolveAsync(actor, input.Roles, ct);
                if (selected == null) return Outcome.Forbidden;
                var oldIds = current.Select(r => r.Id).ToArray();
                var newIds = selected.Select(r => r.Id).ToArray();
                await db.UserRoles.Where(m => m.UserId == id && !newIds.Contains(m.RoleId)).ExecuteDeleteAsync(ct);
                foreach (var added in newIds.Except(oldIds)) db.UserRoles.Add(new() { UserId = id, RoleId = added });
                break;
            case UsersSuspend:
            case UsersActivate:
                if (!ValidText(input.Reason, 500)) return Outcome.Invalid("identity.reason_required");
                if (user.Suspended == (permission == UsersSuspend)) return Outcome.Conflict;
                user.Suspended = permission == UsersSuspend;
                break;
            default: return Outcome.Forbidden;
        }
        user.UpdatedAt = clock.GetUtcNow();
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        await db.SaveChangesAsync(ct);
        if (permission != UsersUpdate)
            await sessions.RevokeQueryAsync(db.Sessions.Where(s => s.UserId == id), "AccessChanged", ct);
        await audit.WriteAsync("Identity", permission, "User", id);
        return await UserAsync(id, ct);
    }

    public async Task<Outcome> RolesAsync(Listing query, CancellationToken ct)
    {
        if (!query.Valid || query.Sort is not (null or "name")) return Outcome.Invalid("identity.invalid_query");
        var rows = db.Roles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.ToUpperInvariant();
            rows = rows.Where(r => r.NormalizedName!.Contains(term));
        }
        var total = await rows.CountAsync(ct);
        var sorted = query.Direction == "desc" ? rows.OrderByDescending(r => r.Name) : rows.OrderBy(r => r.Name);
        var page = await sorted.ThenBy(r => r.Id).Skip(query.Offset).Take(query.PageSize).ToArrayAsync(ct);
        return query.Result(page.Select(RoleView), total);
    }

    public async Task<Outcome> RoleAsync(Me actor, Guid? id, EditRole input, CancellationToken ct)
    {
        if (!ValidRole(input.Name) || input.Permissions is not { Length: > 0 } || input.Permissions.Length > All.Length ||
            input.Permissions.Distinct().Count() != input.Permissions.Length) return Outcome.Invalid("identity.invalid_role");
        if (!MayDelegate(actor.Permissions, input.Permissions)) return Outcome.Forbidden;
        await db.LockAsync("directory", ct);
        var now = clock.GetUtcNow();
        var role = id == null ? new Role { Id = Guid.NewGuid(), CreatedAt = now } : await db.Roles.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (role == null) return Outcome.Missing;
        if (role.System || !MayDelegate(actor.Permissions, role.Permissions) ||
            await db.UserRoles.AnyAsync(m => m.RoleId == role.Id && m.UserId == actor.Id, ct)) return Outcome.Forbidden;
        if (id != null && input.Version != role.ConcurrencyStamp) return Outcome.Conflict;
        role.Name = input.Name;
        role.Permissions = input.Permissions;
        role.UpdatedAt = now;
        if (!(id == null ? await roles.CreateAsync(role) : await roles.UpdateAsync(role)).Succeeded) return Outcome.Conflict;
        if (id != null)
        {
            var members = db.UserRoles.Where(m => m.RoleId == role.Id).Select(m => m.UserId);
            await sessions.RevokeQueryAsync(db.Sessions.Where(s => members.Contains(s.UserId)), "RoleChanged", ct);
        }
        await audit.WriteAsync("Identity", id == null ? "role.created" : "role.updated", "Role", role.Id);
        return new(RoleView(role));
    }

    public async Task<Outcome> SessionsAsync(Me actor, Guid id, bool revoke, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == id && u.Admin, ct)) return Outcome.Missing;
        if (!revoke) return new(await sessions.ListAsync(id, "Admin", actor.SessionId, ct));
        if (!MayManage(actor, await sessions.Roles(id).ToArrayAsync(ct))) return Outcome.Forbidden;
        await sessions.RevokeQueryAsync(db.Sessions.Where(s => s.UserId == id), "AdminRevoked", ct);
        await audit.WriteAsync("Identity", "admin.sessions_revoked", "User", id);
        return new(null, 204);
    }
}
