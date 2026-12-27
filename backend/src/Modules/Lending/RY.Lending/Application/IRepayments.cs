namespace RY.Lending.Application;

internal sealed record RepaymentInput(string AmountRial, string Mode);
internal sealed record RepaymentView(Guid Id, Guid LoanId, string AmountRial, string Status, Guid? JournalId, DateTimeOffset? CompletedAtUtc, string Currency = "IRR");
internal interface IRepayments
{
    Task<RepaymentView> Start(Guid customer, Guid loanId, RepaymentInput input, string key, CancellationToken ct);
    Task<RepaymentView[]> List(Guid customer, Guid loanId, CancellationToken ct);
}
