namespace RY.Settlement.Application;

internal interface ISettlementStore
{
    Task InitializeAsync(CancellationToken token);
}
