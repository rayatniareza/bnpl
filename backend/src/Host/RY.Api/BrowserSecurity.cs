using System.Transactions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace RY.Api;

internal static class BrowserSecurity
{
    public static TransactionScope Begin() => new(TransactionScopeOption.Required,
        new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
        TransactionScopeAsyncFlowOption.Enabled);

    public static async Task ExecuteAsync(HttpContext http, RequestDelegate next, FoundationSettings settings)
    {
        var path = http.Request.Path;
        var scheme = path switch
        {
            var p when p.StartsWithSegments("/api/v1/integration") => "MerchantClient",
            var p when p.StartsWithSegments("/api/v1/admin") || p.StartsWithSegments("/api/v1/auth/admin") => "Admin",
            var p when p.StartsWithSegments("/api/v1/merchant") || p.StartsWithSegments("/api/v1/auth/merchant") => "Merchant",
            var p when p.StartsWithSegments("/api/v1/customers") || p.StartsWithSegments("/api/v1/auth/customer") => "Customer",
            _ => null
        };
        if (scheme is null)
        {
            await next(http);
            return;
        }

        var endpoint = http.GetEndpoint();
        if (endpoint is null)
        {
            await ApiErrors.Problem(404).ExecuteAsync(http);
            return;
        }
        var origin = http.Request.Headers.Origin.ToString();
        var gateway = scheme == "Customer" &&
            (path.StartsWithSegments("/api/v1/customers/me/checkout") || path.StartsWithSegments("/api/v1/auth/customer/otp") ||
             path == "/api/v1/auth/customer/csrf" || path == "/api/v1/auth/customer/status") &&
            origin == settings.BrowserOrigins["Gateway"];
        var integration = scheme == "MerchantClient";
        if (integration ? http.Request.Headers.ContainsKey("Origin") : !gateway && origin != settings.BrowserOrigins[scheme])
        {
            await ApiErrors.Problem(403, "ORIGIN_DENIED").ExecuteAsync(http);
            return;
        }
        if (endpoint.Metadata.GetMetadata<IAuthorizeData>() == null && endpoint.Metadata.GetMetadata<IAllowAnonymous>() == null)
        {
            await ApiErrors.Problem(403, "ACCESS_DENIED").ExecuteAsync(http);
            return;
        }

        // Enlist sequential module contexts in one local Npgsql transaction. Never publish
        // a cookie, document or success response until all writes, including audit, commit.
        var original = http.Response.Body;
        await using var pending = new MemoryStream();
        try
        {
            http.Response.Body = pending;
            // Issue/resend owns separate reservation and activation commits around the SMS call.
            var otpSend = HttpMethods.IsPost(http.Request.Method) &&
                (path.StartsWithSegments("/api/v1/auth/customer/otp/request") ||
                 path.StartsWithSegments("/api/v1/auth/customer/otp/resend"));
            using (var transaction = otpSend ? null : Begin())
            {
                var auth = await http.AuthenticateAsync(scheme);
                if (auth.Succeeded) http.User = auth.Principal!;
                if (!integration && !HttpMethods.IsGet(http.Request.Method) &&
                    !await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
                {
                    await ApiErrors.Problem(400, "CSRF_INVALID").ExecuteAsync(http);
                }
                else
                {
                    await next(http);
                    // Expected denials may persist security events, lockouts and attempt counters.
                    var atomicCommand = integration || path.StartsWithSegments("/api/v1/merchant/clients") || path.StartsWithSegments("/api/v1/admin/finance") ||
                        path.StartsWithSegments("/api/v1/admin/settlement") ||
                        path.StartsWithSegments("/api/v1/admin/treasury") ||
                        path.StartsWithSegments("/api/v1/admin/reconciliation") ||
                         path.StartsWithSegments("/api/v1/admin/collections") ||
                         (!HttpMethods.IsGet(http.Request.Method) &&
                          (path.StartsWithSegments("/api/v1/admin/crm/tickets") || path.StartsWithSegments("/api/v1/admin/crm/categories"))) ||
                         path.StartsWithSegments("/api/v1/customers/me/loans") ||
                         (HttpMethods.IsPost(http.Request.Method) && path.StartsWithSegments("/api/v1/customers/me/support")) ||
                        path.StartsWithSegments("/api/v1/customers/me/checkout") || path.StartsWithSegments("/api/v1/merchant/orders") ||
                        path.StartsWithSegments("/api/v1/admin/payments") ||
                        path.StartsWithSegments("/api/v1/admin/orders") ||
                        path.StartsWithSegments("/api/v1/admin/credit") || path.StartsWithSegments("/api/v1/customers/me/credit") ||
                        path.StartsWithSegments("/api/v1/admin/products") || path.StartsWithSegments("/api/v1/admin/risk");
                    if (atomicCommand ? http.Response.StatusCode is >= 200 and < 300 : http.Response.StatusCode < 500)
                        transaction?.Complete();
                }
            }
        }
        catch
        {
            if (!http.Response.HasStarted)
            {
                http.Response.Headers.Remove("Set-Cookie");
                http.Response.ContentLength = null;
            }
            throw;
        }
        finally { http.Response.Body = original; }
        pending.Position = 0;
        await pending.CopyToAsync(original, http.RequestAborted);
    }
}
