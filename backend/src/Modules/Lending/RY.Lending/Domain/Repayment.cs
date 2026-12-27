namespace RY.Lending.Domain;

internal sealed class Repayment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LoanId { get; init; }
    public Guid IntentId { get; set; }
    public required string Key { get; init; }
    public long Amount { get; init; }
    public required string Mode { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public string Status { get; set; } = "Pending";
    public Guid? JournalId { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}
