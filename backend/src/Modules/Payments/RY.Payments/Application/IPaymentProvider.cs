using RY.Payments.Contracts;
using RY.Payments.Domain;

namespace RY.Payments.Application;

internal interface IPaymentProvider
{
    Task<Attempt?> InquireAsync(Guid intentId, CancellationToken ct);
    Task<Attempt> StartAsync(Intent intent, Simulation mode, CancellationToken ct);
}
