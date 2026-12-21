using RY.Orders.Contracts;

namespace RY.Orders.Application;

internal interface IOrdersStore
{
    Task InitializeAsync(CancellationToken token);
}

internal interface ISalesDesk
{
    Task<OrderView> Create(Guid identity, Guid merchant, Invoice invoice, string key, CancellationToken ct);
    Task<OrderView[]> List(Guid identity, Guid merchant, Guid? order, int page, CancellationToken ct);
    Task<OrderView> Cancel(Guid identity, Guid merchant, Guid order, CancellationToken ct);
}
