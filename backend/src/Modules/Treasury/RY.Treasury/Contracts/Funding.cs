namespace RY.Treasury.Contracts;

public interface IPurchaseFunding
{
    Task AllocateAsync(Guid orderId, long merchantNetRial, DateOnly businessDate, CancellationToken ct);
}

public interface IFundingControlQuery
{
    Task<decimal> ExternalOutstandingAsync(CancellationToken ct);
}

public sealed class TreasuryError(string code, int status = 409) : Exception(code)
{
    public int Status { get; } = status;
}
