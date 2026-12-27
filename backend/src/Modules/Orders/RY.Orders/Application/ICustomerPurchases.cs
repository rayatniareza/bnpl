namespace RY.Orders.Application;

internal sealed record CustomerPurchase(Guid Id, string Number, string Reference, string MerchantName, string Description,
    string GrossRial, string InitialPaymentRial, string PrincipalRial, string Currency, string Status,
    DateTimeOffset ConfirmedAtUtc, Guid ContractId, Guid FacilityId, Guid? InitialPaymentId);

internal sealed record CustomerPurchasePage(CustomerPurchase[] Items, bool HasNext);
internal sealed record CustomerPurchaseReceipt(string OrderNumber, string AmountRial, string Currency,
    string ProviderReference, DateTimeOffset ConfirmedAtUtc);

internal interface ICustomerPurchases
{
    Task<CustomerPurchasePage> List(Guid identity, int page, CancellationToken ct);
    Task<CustomerPurchase?> Find(Guid identity, Guid id, CancellationToken ct);
    Task<CustomerPurchaseReceipt?> Receipt(Guid identity, Guid id, CancellationToken ct);
}
