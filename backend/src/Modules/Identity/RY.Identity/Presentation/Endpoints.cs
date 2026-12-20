using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Identity.Application;
using RY.Identity.Domain;
using static RY.Identity.Domain.Permissions;

namespace RY.Identity.Presentation;

internal static class Endpoints
{
    private static Me Actor(HttpContext http, string scheme = "Admin") => (Me)http.Items[scheme]!;

    private static Client Browser(HttpContext http, string scheme)
    {
        var ip = http.Connection.RemoteIpAddress;
        var source = Convert.ToHexString(SHA256.HashData(ip?.GetAddressBytes() ?? []));
        var masked = ip == null ? "" : ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            ? $"{ip.GetAddressBytes()[0]}.{ip.GetAddressBytes()[1]}.*.*" : string.Join(':', ip.ToString().Split(':').Take(2)) + ":*";
        var ua = http.Request.Headers.UserAgent.ToString();
        var device = ua.Contains("Mobile", StringComparison.OrdinalIgnoreCase) ? "Mobile" : "Browser";
        return new(source, device, masked, (http.Items[scheme] as Me)?.SessionId);
    }

    private static IResult Reply(HttpContext http, Outcome result)
    {
        if (result.Retry != null) http.Response.Headers.RetryAfter = result.Retry.ToString();
        if (result.Code != null) return Results.Problem(statusCode: result.Status, extensions: new Dictionary<string, object?>
        {
            ["code"] = result.Code, ["traceId"] = Activity.Current?.TraceId.ToString() ?? http.TraceIdentifier
        });
        return result.Status == 204 ? Results.NoContent() : Results.Ok(result.Data);
    }

    private static async Task<IResult> SignIn(HttpContext http, string scheme, Outcome result)
    {
        if (result.Data is Me me)
        {
            var identity = new ClaimsIdentity(scheme);
            identity.AddClaim(new(ClaimTypes.NameIdentifier, me.Id.ToString()));
            identity.AddClaim(new("sid", me.SessionId.ToString()));
            await http.SignInAsync(scheme, new ClaimsPrincipal(identity), new AuthenticationProperties
            {
                IsPersistent = true, AllowRefresh = false, ExpiresUtc = me.ExpiresAt
            });
        }
        return Reply(http, result);
    }

    private static async Task<IResult> Logout(HttpContext http, IAuthentication auth, string scheme, Guid? id, CancellationToken ct)
    {
        var actor = Actor(http, scheme);
        var result = await auth.LogoutAsync(scheme, actor, id, ct);
        if (id == null || id == actor.SessionId) await http.SignOutAsync(scheme);
        return Reply(http, result);
    }

    internal static void Map(IEndpointRouteBuilder app)
    {
        var customer = app.MapGroup("/api/v1/auth/customer").WithTags("Customer authentication");
        var admin = app.MapGroup("/api/v1/auth/admin").WithTags("Admin authentication");
        var merchant = app.MapGroup("/api/v1/auth/merchant").WithTags("Merchant authentication");
        customer.MapPost("/otp/request", async (OtpRequest input, HttpContext h, IAuthentication auth, CancellationToken ct) =>
            Reply(h, await auth.IssueAsync(input.Mobile, null, Browser(h, "Customer"), ct))).AllowAnonymous();
        customer.MapPost("/otp/resend", async (Resend input, HttpContext h, IAuthentication auth, CancellationToken ct) =>
            Reply(h, await auth.IssueAsync(null, input.ChallengeId, Browser(h, "Customer"), ct))).AllowAnonymous();
        customer.MapPost("/otp/verify", async (Verify input, HttpContext h, IAuthentication auth, CancellationToken ct) =>
            await SignIn(h, "Customer", await auth.VerifyAsync(input, Browser(h, "Customer"), ct))).AllowAnonymous();
        MapSessions(customer, "Customer", "Customer");
        MapPasswordContext(admin, "Admin");
        MapPasswordContext(merchant, "Merchant");
        MapDirectory(app.MapGroup("/api/v1/admin").RequireAuthorization("Admin").WithTags("Administration"));
    }

    private static void MapPasswordContext(RouteGroupBuilder group, string scheme)
    {
        var policy = scheme + "Session";
        group.MapPost("/login", async (Login input, HttpContext h, IAuthentication auth, CancellationToken ct) =>
            await SignIn(h, scheme, await auth.LoginAsync(scheme, input, Browser(h, scheme), ct))).AllowAnonymous();
        group.MapPost("/change-password", async (ChangePassword input, HttpContext h, IAuthentication auth, CancellationToken ct) =>
            await SignIn(h, scheme, await auth.ChangeAsync(scheme, Actor(h, scheme), input, Browser(h, scheme), ct))).RequireAuthorization(policy);
        MapSessions(group, scheme, policy);
    }

    private static void MapSessions(RouteGroupBuilder group, string scheme, string policy)
    {
        group.MapGet("/status", (HttpContext h) => Results.Ok(new { authenticated = h.Items[scheme] is Me })).AllowAnonymous();
        group.MapGet("/me", (HttpContext h) => Results.Ok(Actor(h, scheme))).RequireAuthorization(policy);
        group.MapGet("/sessions", (HttpContext h, IAuthentication auth, CancellationToken ct) =>
            auth.SessionsAsync(scheme, Actor(h, scheme), ct)).RequireAuthorization(scheme);
        group.MapDelete("/sessions/{id:guid}", (Guid id, HttpContext h, IAuthentication auth, CancellationToken ct) =>
            Logout(h, auth, scheme, id, ct)).RequireAuthorization(scheme);
        group.MapPost("/logout", (HttpContext h, IAuthentication auth, CancellationToken ct) =>
            Logout(h, auth, scheme, Actor(h, scheme).SessionId, ct)).RequireAuthorization(policy);
        group.MapPost("/logout-all", (HttpContext h, IAuthentication auth, CancellationToken ct) =>
            Logout(h, auth, scheme, null, ct)).RequireAuthorization(policy);
    }

    private static void MapDirectory(RouteGroupBuilder group)
    {
        group.MapGet("/permissions", (bool? details) => details == true ? Results.Ok(Catalog) : Results.Ok(All))
            .RequireAuthorization(RolesRead);
        group.MapGet("/roles", async (HttpContext h, IAdministration api, CancellationToken ct, int? page,
            int? pageSize, string? search, string? sort, string? direction) => Reply(h,
            await api.RolesAsync(new(page ?? 1, pageSize ?? 20, search, sort, direction, null), ct))).RequireAuthorization(RolesRead);
        group.MapPost("/roles", async (EditRole input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.RoleAsync(Actor(h), null, input, ct))).RequireAuthorization(RolesCreate);
        group.MapPut("/roles/{id:guid}", async (Guid id, EditRole input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.RoleAsync(Actor(h), id, input, ct))).RequireAuthorization(RolesUpdate);
        group.MapGet("/users", async (HttpContext h, IAdministration api, CancellationToken ct, int? page,
            int? pageSize, string? search, string? sort, string? direction, bool? suspended) => Reply(h,
            await api.UsersAsync(new(page ?? 1, pageSize ?? 20, search, sort, direction, suspended), ct))).RequireAuthorization(UsersRead);
        group.MapGet("/users/{id:guid}", async (Guid id, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.UserAsync(id, ct))).RequireAuthorization(UsersRead);
        group.MapPost("/users", async (CreateUser input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.CreateAsync(Actor(h), input, ct))).RequireAuthorization(UsersCreate, Assign);
        group.MapPut("/users/{id:guid}", async (Guid id, EditUser input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.EditAsync(Actor(h), id, UsersUpdate, input, ct))).RequireAuthorization(UsersUpdate);
        group.MapPut("/users/{id:guid}/roles", async (Guid id, EditUser input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.EditAsync(Actor(h), id, ManageRoles, input, ct))).RequireAuthorization(ManageRoles, Assign);
        group.MapPost("/users/{id:guid}/suspend", async (Guid id, EditUser input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.EditAsync(Actor(h), id, UsersSuspend, input, ct))).RequireAuthorization(UsersSuspend);
        group.MapPost("/users/{id:guid}/activate", async (Guid id, EditUser input, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.EditAsync(Actor(h), id, UsersActivate, input, ct))).RequireAuthorization(UsersActivate);
        group.MapGet("/users/{id:guid}/sessions", async (Guid id, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.SessionsAsync(Actor(h), id, false, ct))).RequireAuthorization(UsersRead, SessionsRead);
        group.MapPost("/users/{id:guid}/sessions/revoke", async (Guid id, HttpContext h, IAdministration api, CancellationToken ct) =>
            Reply(h, await api.SessionsAsync(Actor(h), id, true, ct))).RequireAuthorization(UsersRead, SessionsRevoke);
    }
}
