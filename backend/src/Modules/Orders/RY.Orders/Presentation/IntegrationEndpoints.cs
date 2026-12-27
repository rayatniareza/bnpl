using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RY.Orders.Application;
using RY.Orders.Contracts;

namespace RY.Orders.Presentation;

internal sealed class ClientAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IIntegrationDesk desk) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var actor = await desk.Authenticate(header[7..], Context.RequestAborted);
        if (actor is null) return AuthenticateResult.Fail("Invalid merchant client");
        Context.Items[typeof(Capability)] = actor;
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ClientId.ToString()),
            new Claim("client", actor.ClientId.ToString())], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}

internal static class IntegrationEndpoints
{
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static Capability Require(HttpContext context, string permission) =>
        context.Items[typeof(Capability)] is Capability c && c.Scopes.Contains(permission) ? c : throw new OrderError("client.forbidden", 403);

    private static async Task<OrderView> Owned(ISalesDesk desk, Capability client, Guid id, CancellationToken ct)
    {
        var result = (await desk.List(client.OwnerId, client.MerchantId, id, 1, ct)).SingleOrDefault();
        return result?.TerminalId == client.TerminalId ? result : throw new OrderError("order.not_found", 404);
    }

    internal static void Map(IEndpointRouteBuilder app)
    {
        var browser = app.MapGroup("/api/v1/merchant/clients").RequireAuthorization("Merchant").WithTags("Integration clients");
        browser.MapGet("", (Guid merchantId, ClaimsPrincipal user, IIntegrationDesk desk, CancellationToken ct) =>
            desk.List(Actor(user), merchantId, ct));
        browser.MapPost("", (Guid merchantId, ClientRegistration request, HttpContext http, IIntegrationDesk desk, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return desk.Issue(Actor(http.User), merchantId, request, ct);
        });
        foreach (var change in new[] { "rotate", "revoke" })
            browser.MapPost($"/{{id:guid}}/{change}", (Guid merchantId, Guid id, HttpContext http, IIntegrationDesk desk, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return desk.Change(Actor(http.User), merchantId, id, change == "revoke", ct);
            });

        var group = app.MapGroup("/api/v1/integration").RequireAuthorization("MerchantClient").WithTags("Merchant server API");
        group.MapPost("/orders", (Invoice invoice, HttpContext context, ISalesDesk desk, CancellationToken ct) =>
        {
            var client = Require(context, "create");
            if (client.TerminalId != invoice.TerminalId) throw new OrderError("client.forbidden", 403);
            return desk.Create(client.OwnerId, client.MerchantId, invoice, context.Request.Headers["Idempotency-Key"].ToString(), ct);
        }).WithDescription("Server only: Authorization: Bearer <terminal credential>. Supply a unique Idempotency-Key and integer Rial strings.");
        group.MapGet("/orders/{id:guid}", (Guid id, HttpContext context, ISalesDesk desk, CancellationToken ct) =>
            Owned(desk, Require(context, "read"), id, ct));
        group.MapPost("/orders/{id:guid}/cancel", async (Guid id, HttpContext context, ISalesDesk desk, CancellationToken ct) =>
        {
            var client = Require(context, "cancel");
            await Owned(desk, client, id, ct);
            return await desk.Cancel(client.OwnerId, client.MerchantId, id, ct);
        });
        group.MapPost("/webhooks", (WebhookDestination request, HttpContext context, IIntegrationDesk desk, CancellationToken ct) =>
            desk.Subscribe(Require(context, "webhooks").ClientId, request.Receiver, ct));
        group.MapPost("/orders/{id:guid}/refunds", (Guid id, RefundInput input, HttpContext context, IRefunds refunds, CancellationToken ct) =>
        {
            var client = Require(context, "refund");
            return refunds.Request(client.OwnerId, client.MerchantId, id, context.Request.Headers["Idempotency-Key"].ToString(), input, client.TerminalId, ct);
        });
        group.MapGet("/webhooks", (HttpContext context, IIntegrationDesk desk, CancellationToken ct) =>
            desk.History(Require(context, "webhooks").ClientId, ct));
    }
}
