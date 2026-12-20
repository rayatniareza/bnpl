using RY.Audit.Domain;

namespace RY.Audit.Application;

internal interface IAuditStore
{
    Task InitializeAsync(CancellationToken token);
    Task AppendAsync(AuditEvent entry, CancellationToken token);
    Task<AuditEvent?> FindAsync(Guid id, CancellationToken token);
    Task<(List<AuditEvent> Items, int Total)> SearchAsync(AuditQuery query, CancellationToken token);
}
