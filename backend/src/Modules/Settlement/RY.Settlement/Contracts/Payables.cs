using RY.Merchants.Contracts;

namespace RY.Settlement.Contracts;

public sealed record SaleAccrual(Guid OrderId, Guid MerchantId, Guid BranchId, Guid JournalId, DateOnly SaleDate,
    MerchantContract Agreement, long GrossRial, long CommissionRial, long NetRial);
public sealed record PayableView(Guid OrderId, Guid MerchantId, Guid BranchId, Guid JournalId, DateOnly? EligibleOn,
    string GrossRial, string CommissionRial, string NetRial, string PayableRial, string PaidRial, string ReceivableRial,
    Guid? BatchId, string Currency = "IRR");
public interface IMerchantPayables
{
    Task AccrueAsync(SaleAccrual sale, CancellationToken ct);
    Task<PayableView[]> ListAsync(Guid? actor, Guid? merchant, int page, CancellationToken ct);
}
public sealed class SettlementError(string code, int status = 409) : Exception(code)
{
    public int Status { get; } = status;
}
