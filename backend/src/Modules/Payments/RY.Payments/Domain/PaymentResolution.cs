using RY.Payments.Contracts;

namespace RY.Payments.Domain;

internal sealed class PaymentResolution
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid IntentId { get; init; }
    public required string Key { get; init; }
    public PaymentStatus Outcome { get; init; }
    public required string Reason { get; init; }
    public Guid ActorId { get; init; }
    public required string Status { get; set; }
    public DateTimeOffset RequestedAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}
