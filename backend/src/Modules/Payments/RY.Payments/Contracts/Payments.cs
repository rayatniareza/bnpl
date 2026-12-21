namespace RY.Payments.Contracts;

public enum PaymentPurpose { PurchaseInitialPayment, InstallmentRepayment, PartialRepayment, EarlySettlement, CustomerRefund, MerchantPayout, FundingReceipt, FundingRepayment }
public enum Simulation { Success, Failure, Cancel, Timeout, Unknown, DelayedSuccess }
public enum PaymentStatus { Pending, Succeeded, Failed, Cancelled, PendingResolution }

// Purchase reference is the reservation ID; repayment and refund references are immutable business operation IDs.
public sealed record PaymentRequest(PaymentPurpose Purpose, Guid BusinessId, Guid PartyId, long AmountRial, string Key);
public sealed record PaymentResult(Guid Id, PaymentPurpose Purpose, Guid BusinessId, Guid PartyId,
    long AmountRial, PaymentStatus Status, Guid? EvidenceId, string? ProviderReference, DateTimeOffset CreatedAtUtc);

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
