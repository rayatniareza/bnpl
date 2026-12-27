namespace RY.Orders.Application;

internal sealed record RefundItemRequest(string ProductReference, int Quantity);
internal sealed record RefundableLine(string ProductReference, string Description, int OriginalQuantity, int ClaimedQuantity, string TotalRial);
internal sealed record RefundOptions(bool CanRequest, string RemainingRial, RefundableLine[] Lines);
internal sealed record RefundInput(string? AmountRial, string Reason, string Simulation = "success", RefundItemRequest[]? Items = null);
internal sealed record CashRetryInput(string Reason, string Simulation = "success");
internal sealed record RefundCashAttemptView(int Attempt, Guid IntentId, string Simulation, string Status, string Reason,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? CompletedAtUtc);
internal sealed record RefundView(Guid Id, Guid OrderId, string GrossRial, string PrincipalRial, string CashRial,
    string CommissionRial, string Status, Guid? JournalId, Guid? CashJournalId, string Currency = "IRR");
internal sealed record OperatorRefund(RefundView Refund, string Reason, DateTimeOffset CreatedAtUtc);
internal sealed record OperatorRefundPage(OperatorRefund[] Items, bool HasNext);
internal sealed record OperatorRefundDetail(OperatorRefund Record, RefundCashAttemptView[] Attempts, bool CanRetryCash);

internal interface IRefunds
{
    Task<RefundView> Request(Guid actor, Guid merchant, Guid id, string key, RefundInput input, Guid? terminal, CancellationToken ct);
    Task<RefundView[]> List(Guid actor, Guid merchant, Guid id, Guid? terminal, CancellationToken ct);
    Task<OperatorRefundPage> OperatorList(int page, Guid? orderId, CancellationToken ct);
    Task<OperatorRefundDetail?> OperatorDetail(Guid refundId, CancellationToken ct);
    Task<RefundOptions> Options(Guid actor, Guid merchant, Guid id, CancellationToken ct);
    Task<RefundCashAttemptView[]> CashAttempts(Guid actor, Guid merchant, Guid orderId, Guid refundId, Guid? terminal, CancellationToken ct);
    Task<RefundView> RetryCash(Guid actor, Guid refundId, string key, CashRetryInput input, CancellationToken ct);
    Task<RefundView[]> LateReceipts(CancellationToken ct);
    Task<RefundView> AuthorizeLateRefund(Guid actor, Guid id, CancellationToken ct);
}
