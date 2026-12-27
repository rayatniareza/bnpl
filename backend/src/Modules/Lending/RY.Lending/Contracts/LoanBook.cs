using RY.Products.Contracts;

namespace RY.Lending.Contracts;

public sealed record ScheduledPart(int Number, DateOnly DueDate, long AmountRial, bool Checkout);
public interface IInstallmentSchedule
{
    ScheduledPart[] Calculate(ProductTerms terms, long grossRial, DateOnly date);
}
public sealed record LoanOpening(Guid OrderId, Guid CustomerId, Guid MerchantId, Guid FacilityId, Guid DrawId,
    Guid? OrganizationId, long GrossRial, long PrincipalRial, ProductTerms Terms, DateOnly AccountingDate);
public interface ILoanBook
{
    Task<decimal> OutstandingTotalAsync(CancellationToken ct);
    Task<Guid> OpenAsync(LoanOpening opening, CancellationToken ct);
    Task<long> ReduceForRefundAsync(Guid loanId, Guid refundId, long grossRefund, CancellationToken ct);
    Task<LoanSummary[]> ListAsync(Guid? customerId, Guid? id, int page, CancellationToken ct);
}
public sealed record DuePrincipal(Guid InstallmentId, Guid CustomerId, Guid LoanId, DateOnly DueDate, long RemainingRial);
public interface IDuePrincipalQuery
{
    Task<DuePrincipal[]> ScanAsync(DateOnly date, Guid cursor, CancellationToken ct);
    Task<DuePrincipal[]> FindAsync(Guid[] installmentIds, CancellationToken ct);
}
public sealed record LoanSummary(Guid Id, string Number, Guid OrderId, Guid CustomerId, Guid MerchantId,
    Guid FacilityId, Guid DrawId, string GrossRial, string InitialRial, string FinancedRial, string OutstandingRial,
    string RepaidRial, string RefundedRial, string Status, DateOnly Maturity, InstallmentSummary[] Installments, string Currency = "IRR");
public sealed record InstallmentSummary(Guid Id, int Number, DateOnly DueDate, string OriginalRial, string PaidRial,
    string ReductionRial, string RemainingRial, bool Checkout, int DaysPastDue, string Status);
public sealed class LendingError(string code, int status = 409) : Exception(code)
{
    public int Status { get; } = status;
}
