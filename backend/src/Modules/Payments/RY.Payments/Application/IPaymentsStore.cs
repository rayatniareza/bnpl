namespace RY.Payments.Application;

internal interface IPaymentsStore
{
    Task InitializeAsync(CancellationToken token);
}
