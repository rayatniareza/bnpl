namespace RY.Settlement.Application;

internal interface IOrderPayableQuery
{
    Task<OrderPayableView?> FindAsync(Guid orderId, CancellationToken ct);
}

internal sealed record OrderPayableView(Guid OrderId, Guid MerchantId, Guid BranchId, Guid AgreementId, Guid JournalId,
    DateOnly? EligibleOn, bool Held, Guid? BatchId, string GrossRial, string CommissionRial, string NetRial,
    string AdjustedRial, string RemainingRial, string PaidRial, string ReceivableRial, string Currency = "IRR");
