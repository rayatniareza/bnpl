namespace RY.Reconciliation.Application;

internal interface IReconciliationStore
{
    Task InitializeAsync(CancellationToken token);
}
