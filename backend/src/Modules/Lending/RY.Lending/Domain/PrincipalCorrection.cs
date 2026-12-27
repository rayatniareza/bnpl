namespace RY.Lending.Domain;

internal sealed record PrincipalCorrection(Guid Id, Guid LoanId, long GrossRefund, long Principal, DateTimeOffset CreatedAtUtc);
