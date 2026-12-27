namespace RY.Payments.Domain;

internal sealed class PspDeposit
{
    public Guid ReceiptId { get; init; }
    public Guid IntentId { get; init; }
    public Guid RequestedBy { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public Guid? JournalId { get; set; }
}
