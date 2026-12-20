namespace RY.Audit.Domain;

internal sealed class AuditEvent
{
    private AuditEvent() { }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public DateTimeOffset OccurredAt { get; private init; }
    public string ActorType { get; private init; } = null!;
    public Guid? ActorId { get; private init; }
    public string Module { get; private init; } = null!;
    public string Action { get; private init; } = null!;
    public string TargetType { get; private init; } = null!;
    public Guid TargetId { get; private init; }
    public string Outcome { get; private init; } = null!;
    public string? ReasonCode { get; private init; }
    public Guid CorrelationId { get; private init; }
    public string? TraceId { get; private init; }
    public string? RequestMethod { get; private init; }

    public static AuditEvent Create(DateTimeOffset occurredAt, string actorType, Guid? actorId,
        string module, string action, string targetType, Guid targetId, string outcome,
        string? reasonCode, Guid correlationId, string? traceId, string? requestMethod) => new()
    {
        OccurredAt = occurredAt.ToUniversalTime(), ActorType = Code(actorType), ActorId = actorId,
        Module = Code(module), Action = Code(action), TargetType = Code(targetType), TargetId = targetId,
        Outcome = Code(outcome), ReasonCode = reasonCode is null ? null : Code(reasonCode),
        CorrelationId = correlationId, TraceId = traceId,
        RequestMethod = requestMethod is "GET" or "POST" or "PUT" or "DELETE" or "PATCH" ? requestMethod : null
    };

    private static string Code(string value) => value.Length is > 0 and <= 96 && char.IsAsciiLetter(value[0]) &&
        value.All(c => char.IsAsciiLetter(c) || c is '.' or '_' or '-')
        ? value : throw new ArgumentException("Expected a machine-readable audit code.");
}
