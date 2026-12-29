namespace RY.Audit.Contracts;

public interface IAuditWriter
{
    Task WriteAsync(string module, string action, string targetType, Guid targetId,
        string outcome = "Success", string? reasonCode = null, Guid? actorId = null, CancellationToken ct = default);
}
