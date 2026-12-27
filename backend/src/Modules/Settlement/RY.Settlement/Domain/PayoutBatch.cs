namespace RY.Settlement.Domain;

internal sealed class PayoutBatch
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid MerchantId { get; init; }
    public Guid MakerId { get; init; }
    public Guid? ApproverId { get; set; }
    public Guid BankAccountId { get; init; }
    public long BankAccountVersion { get; init; }
    public long AmountRial { get; init; }
    public required string Key { get; init; }
    public required string Simulation { get; init; }
    public string Status { get; set; } = "PendingApproval";
    public Guid? IntentId { get; set; }
    public Guid? JournalId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public List<PayoutItem> Items { get; } = [];
}

internal sealed record PayoutItem(Guid BatchId, Guid OrderId, long AmountRial);
