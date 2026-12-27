namespace RY.Notifications.Contracts;

public enum NoticeAudience { Customer, Merchant }
public enum NoticeKind { PurchaseConfirmed, PurchaseFailed, InstallmentDue, InstallmentOverdue, RepaymentReceived, RefundCompleted, SettlementCompleted, PaymentRequiresInvestigation }
public interface INotificationPublisher
{
    Task PublishAsync(NoticeAudience audience, Guid recipient, NoticeKind kind, Guid reference, CancellationToken ct);
}
