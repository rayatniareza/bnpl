namespace RY.Treasury.Application;

internal interface IOrderAllocationsQuery
{
    Task<OrderAllocationsPage> ListAsync(Guid orderId, int page, CancellationToken ct);
}

internal sealed record OrderAllocationsPage(OrderAllocationView[] Items, bool HasNext);
internal sealed record OrderAllocationView(Guid OrderId, Guid SourceId, string SourceCode, string SourceName,
    string SourceType, string AgreementReference, DateTimeOffset CreatedAtUtc, string AmountRial, string Currency = "IRR");
