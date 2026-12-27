namespace RY.Treasury.Domain;

internal sealed class FundingSource
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string AgreementReference { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly EffectiveTo { get; init; }
    public long Ceiling { get; init; }
    public int AnnualCostBasisPoints { get; init; }
    public long Received { get; set; }
    public long Repaid { get; set; }
    public long Allocated { get; set; }
    public bool IsInternal => Type == "InternalCapital";
    public long Available => checked(Received - Repaid - Allocated);
}

internal sealed class FundingTransfer
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid SourceId { get; init; }
    public Guid MakerId { get; init; }
    public Guid? ApproverId { get; set; }
    public required string Key { get; init; }
    public required string Status { get; set; }
    public bool Repayment { get; init; }
    public long Amount { get; init; }
    public Guid? IntentId { get; set; }
    public Guid? JournalId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}

internal sealed record Allocation(Guid OrderId, Guid SourceId, long Amount, DateTimeOffset CreatedAtUtc);
