namespace RY.Reconciliation.Domain;

internal sealed class Statement
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public required string Kind { get; init; }
    public required string Digest { get; init; }
    public required string LinesJson { get; init; }
    public DateTimeOffset? ConfirmedAtUtc { get; set; }
    public string? ResultJson { get; set; }
}
