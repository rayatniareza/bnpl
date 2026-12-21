namespace RY.Treasury.Application;

internal interface ITreasuryStore
{
    Task InitializeAsync(CancellationToken token);
}
