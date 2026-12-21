namespace RY.Lending.Application;

internal interface ILendingStore
{
    Task InitializeAsync(CancellationToken token);
}
