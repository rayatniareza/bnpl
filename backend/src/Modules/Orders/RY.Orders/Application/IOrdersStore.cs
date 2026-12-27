using RY.Orders.Contracts;

namespace RY.Orders.Application;

internal interface IOrdersStore
{
    Task InitializeAsync(CancellationToken token);
}

internal interface ISalesDesk
{
    Task<OrderView> Create(Guid identity, Guid merchant, Invoice invoice, string key, CancellationToken ct);
    Task<OrderView[]> List(Guid identity, Guid merchant, Guid? order, int page, CancellationToken ct, bool confirmedOnly = false, OrderFilters? filters = null);
    Task<MerchantSalesOverview> Overview(Guid identity, Guid merchant, int days, CancellationToken ct);
    Task<OrderView> Cancel(Guid identity, Guid merchant, Guid order, CancellationToken ct);
}

internal sealed record MerchantRecentSale(Guid Id, string Number, string Reference, string GrossRial);
internal sealed record OrderFilters(string? Reference, string? Status, Guid? BranchId, Guid? TerminalId, DateOnly? From, DateOnly? Through);
internal sealed record MerchantSalesOverview(DateOnly From, DateOnly Through, long ConfirmedCount, long PendingCount,
    string GrossRial, string OriginalCommissionRial, string OriginalNetRial, MerchantRecentSale[] Recent, string Currency = "IRR");
