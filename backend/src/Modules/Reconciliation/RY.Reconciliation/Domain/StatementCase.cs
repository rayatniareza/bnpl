namespace RY.Reconciliation.Domain;

internal sealed class StatementCase
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid StatementId { get; init; }
    public int RowNumber { get; init; }
    public required string Reference { get; init; }
    public required string Status { get; set; }
    public Guid InvestigatorId { get; init; }
    public required string InvestigationReason { get; init; }
    public string? InvestigationNote { get; init; }
    public DateTimeOffset InvestigatedAtUtc { get; init; }
    public Guid? ResolverId { get; set; }
    public string? ResolutionCode { get; set; }
    public string? ResolutionNote { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
}

internal sealed class StatementCaseAction
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CaseId { get; init; }
    public required string Action { get; init; }
    public Guid ActorId { get; init; }
    public required string ReasonCode { get; init; }
    public string? Note { get; init; }
    public DateTimeOffset AtUtc { get; init; }
}
