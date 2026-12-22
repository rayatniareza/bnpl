namespace RY.Orders.Domain;

internal sealed class ApiClient
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid MerchantId { get; init; }
    public required Guid TerminalId { get; init; }
    public required Guid OwnerId { get; init; }
    public required string[] Scopes { get; init; }
    public required byte[] SecretDigest { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public bool Subscribed { get; set; }
}

internal sealed class Delivery
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ClientId { get; init; }
    public required Guid OrderId { get; init; }
    public required long OrderVersion { get; init; }
    public required string Event { get; init; }
    public required string Payload { get; init; }
    public required DateTimeOffset NextAttempt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
}

internal sealed record DeliveryAttempt(Guid DeliveryId, int Number, DateTimeOffset Timestamp, string Result);
internal sealed record LocalReceipt(Guid DeliveryId, DateTimeOffset ReceivedAt, string Payload);
