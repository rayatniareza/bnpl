namespace RY.Payments.Contracts;

public enum PaymentPurpose { PurchaseInitialPayment, InstallmentRepayment, PartialRepayment, EarlySettlement, CustomerRefund, MerchantPayout, FundingReceipt, FundingRepayment, PspDeposit }
public enum Simulation { Success, Failure, Cancel, Timeout, Unknown, DelayedSuccess }
public enum PaymentStatus { Pending, Succeeded, Failed, Cancelled, PendingResolution }

// Purchase reference is the reservation ID; repayment and refund references are immutable business operation IDs.
public sealed record PaymentRequest(PaymentPurpose Purpose, Guid BusinessId, Guid PartyId, long AmountRial, string Key);
public sealed record PaymentResult(Guid Id, PaymentPurpose Purpose, Guid BusinessId, Guid PartyId,
    long AmountRial, PaymentStatus Status, Guid? EvidenceId, string? ProviderReference, DateTimeOffset CreatedAtUtc);
public sealed record ManualPaymentResolutionInput(string Outcome, string Reason);
public sealed record PaymentResolutionView(Guid Id, Guid IntentId, PaymentStatus Outcome, string Reason, Guid ActorId,
    string Status, DateTimeOffset RequestedAtUtc, DateTimeOffset? CompletedAtUtc);

public interface IManualPaymentResolution
{
    Task<PaymentResolutionView> RequestAsync(Guid actor, Guid intentId, string key, ManualPaymentResolutionInput input, CancellationToken ct);
    Task<PaymentResolutionView[]> ListAsync(string? status, int page, CancellationToken ct);
}

public interface IPaymentOperations
{
    Task<IReadOnlyList<PaymentResult>> RecentAsync(PaymentStatus? status, int page, CancellationToken ct);
    Task<PaymentResult> InitiateAsync(PaymentRequest request, CancellationToken ct);
    Task<PaymentResult?> FindAsync(Guid id, CancellationToken ct);
    Task<PaymentResult> SimulateAsync(Guid id, Simulation scenario, CancellationToken ct);
    Task<PaymentResult> InquireAsync(Guid id, CancellationToken ct);
    Task<PaymentResult> ConsumeAsync(Guid id, PaymentPurpose purpose, Guid businessId, Guid partyId, long amountRial, CancellationToken ct);
}

public sealed class PaymentException(string code) : Exception(code);

public sealed record ReceiptMatch(string Reference, PaymentPurpose Purpose, long AmountRial, bool Applied);
public interface IPaymentReconciliation
{
    Task<decimal> UnsettledPspTotalAsync(CancellationToken ct);
    Task<ReceiptMatch[]> MatchAsync(string[] references, CancellationToken ct);
    Task<long> CountUnappliedAsync(CancellationToken ct);
}
