namespace RY.Orders.Contracts;

public sealed class OrderError(string code, int status = 409) : Exception(code)
{
    public int Status { get; } = status;
}

public sealed record InvoiceLine(string ProductReference, string Description, int Quantity, string UnitPriceRial, string DiscountRial = "0");
public sealed record Invoice(Guid BranchId, Guid TerminalId, string Reference, string Description,
    string? AmountRial, int ValidMinutes, InvoiceLine[]? Items = null);
public sealed record CheckoutOption(Guid FacilityId, Guid ProductVersionId, string ProductName, string AvailableRial,
    string InitialRial, string PrincipalRial, string[] FutureRial, DateOnly[] DueDates);
public sealed record CheckoutView(string Number, string MerchantName, string GrossRial, string Status,
    DateTimeOffset ExpiresAtUtc, string? InitialRial, string? PrincipalRial, CheckoutOption[] Options);
public sealed record OrderView(Guid Id, string Number, string Reference, string MerchantName, string Description,
    string GrossRial, string Status, DateTimeOffset ExpiresAtUtc, string? ImmediateRial, string? PrincipalRial,
    Guid? ContractId, Guid? JournalId, Guid BranchId, Guid TerminalId, DateTimeOffset CreatedAtUtc,
    string? CommissionRial, string? MerchantNetRial, string? CheckoutToken, string Currency = "IRR");
