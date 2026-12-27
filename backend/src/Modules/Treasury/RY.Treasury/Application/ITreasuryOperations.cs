namespace RY.Treasury.Application;

internal sealed record SourceInput(string Code, string Name, string Type, string AgreementReference, DateOnly EffectiveFrom, DateOnly EffectiveTo, string CeilingRial, int AnnualCostBasisPoints);
internal sealed record SourceView(Guid Id, string Code, string Name, string Type, string CeilingRial, string ReceivedRial, string RepaidRial, string AllocatedRial, string AvailableRial);
internal sealed record TransferInput(Guid SourceId, string AmountRial, bool Repayment = false);
internal sealed record TransferView(Guid Id, Guid SourceId, Guid MakerId, Guid? ApproverId, string AmountRial, bool Repayment, string Status, Guid? JournalId);
internal interface ITreasuryOperations
{
    Task<SourceView[]> Sources(CancellationToken ct);
    Task<SourceView> Define(Guid actor, SourceInput input, CancellationToken ct);
    Task<TransferView> Request(Guid actor, TransferInput input, string key, CancellationToken ct);
    Task<TransferView> Approve(Guid actor, Guid id, CancellationToken ct);
    Task<TransferView[]> Transfers(CancellationToken ct);
}
