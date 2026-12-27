namespace RY.Settlement.Application;

internal sealed record MerchantBatch(Guid Id, string Status, string AmountRial, DateTimeOffset CreatedAtUtc, string Currency = "IRR");
internal sealed record MerchantBatchLine(Guid OrderId, string GrossRial, string CommissionRial, string AmountRial, string Currency = "IRR");
internal sealed record MerchantBatchPage(MerchantBatch[] Items, bool HasNext);
internal sealed record MerchantBatchDetail(MerchantBatch Batch, MerchantBatchLine[] Items, bool HasNext);

internal interface IMerchantStatements
{
    Task<MerchantBatchPage> List(Guid actor, Guid merchant, int page, CancellationToken ct);
    Task<MerchantBatchDetail> Detail(Guid actor, Guid merchant, Guid id, int page, CancellationToken ct);
}
