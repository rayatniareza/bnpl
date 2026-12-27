namespace RY.Orders.Domain;

internal sealed class RefundCashAttempt
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid RefundId { get; init; }
    public int Attempt { get; init; }
    public required string RequestKey { get; init; }
    public Guid IntentId { get; init; }
    public required string Simulation { get; init; }
    public required string Reason { get; init; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}
