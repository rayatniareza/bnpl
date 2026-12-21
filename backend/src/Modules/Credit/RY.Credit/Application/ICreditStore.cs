namespace RY.Credit.Application;

internal interface ICreditStore
{
    Task InitializeAsync(CancellationToken token);
}
