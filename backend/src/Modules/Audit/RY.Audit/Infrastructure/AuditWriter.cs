using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RY.Audit.Application;
using RY.Audit.Contracts;
using RY.Audit.Domain;

namespace RY.Audit.Infrastructure;

internal sealed class AuditWriter(IAuditStore store, IHttpContextAccessor accessor, TimeProvider clock) : IAuditWriter
{
    public Task WriteAsync(string module, string action, string targetType, Guid targetId,
        string outcome = "Success", string? reasonCode = null, Guid? actorId = null, CancellationToken ct = default)
    {
        var http = accessor.HttpContext;
        var path = http?.Request.Path;
        var merchantPath = path?.StartsWithSegments("/api/v1/auth/merchant") == true ||
            path?.StartsWithSegments("/api/v1/merchant") == true;
        if ((!merchantPath || actorId is null) && http?.User.Identity?.IsAuthenticated == true &&
            Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var principal))
            actorId = principal;

        var actorType = http is null ? "System" : actorId is null ? "Anonymous" : merchantPath ? "Merchant" :
            path?.StartsWithSegments("/api/v1/admin") == true || path?.StartsWithSegments("/api/v1/auth/admin") == true
                ? "Admin" : "Customer";
        var correlation = Guid.TryParse(http?.Response.Headers["X-Correlation-ID"].ToString(), out var id) ? id : Guid.NewGuid();
        var entry = AuditEvent.Create(clock.GetUtcNow(), actorType, actorId, module, action, targetType, targetId,
            outcome, reasonCode, correlation, Activity.Current?.TraceId.ToString(), http?.Request.Method);
        return store.AppendAsync(entry, ct.CanBeCanceled ? ct : http?.RequestAborted ?? CancellationToken.None);
    }
}
