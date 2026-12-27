using RY.Orders.Contracts;

namespace RY.Orders.Application;

internal sealed record OperatorOrderPage(OrderView[] Items, bool HasNext);
internal sealed record OperatorOrderEvent(string Status, DateTimeOffset AtUtc);
internal sealed record OperatorOrder(OrderView Order, Guid MerchantId, Guid? FacilityId, Guid? ReservationId,
    Guid? DrawId, Guid? InitialPaymentId, OperatorOrderEvent[] History);

internal interface IOperatorOrders
{
    Task<OperatorOrderPage> Recent(int page, CancellationToken ct);
    Task<OperatorOrder?> Find(Guid id, CancellationToken ct);
}
