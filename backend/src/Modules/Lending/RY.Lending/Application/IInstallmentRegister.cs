using RY.Lending.Contracts;

namespace RY.Lending.Application;

internal sealed record RegisteredInstallment(Guid LoanId, Guid OrderId, InstallmentSummary Installment);
internal sealed record InstallmentRegisterPage(RegisteredInstallment[] Items, bool HasNext);

internal interface IInstallmentRegister
{
    Task<InstallmentRegisterPage> List(int page, string? balance, CancellationToken ct);
}
