namespace RY.Payments.Application;

internal sealed record DepositView(Guid ReceiptId, Guid IntentId, Guid? JournalId);
internal interface IPspDeposits
{
    Task<DepositView?> Find(Guid receiptId, CancellationToken ct);
    Task<DepositView> Request(Guid receiptId, Guid actor, CancellationToken ct);
}
