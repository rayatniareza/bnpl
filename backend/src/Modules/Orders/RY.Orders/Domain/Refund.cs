namespace RY.Orders.Domain;

internal sealed class Refund
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OrderId { get; init; }
    public Guid ActorId { get; init; }
    public required string Key { get; init; }
    public required string Reason { get; init; }
    public required string Simulation { get; init; }
    public string? ItemsJson { get; init; }
    public long Gross { get; init; }
    public long Principal { get; set; }
    public long Cash { get; set; }
    public long Commission { get; set; }
    public Guid? JournalId { get; set; }
    public Guid? CashJournalId { get; set; }
    public Guid? IntentId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public string Status { get; set; } = "Requested";
}
