namespace RY.Ledger.Application;

internal interface ILedgerStore
{
    Task InitializeAsync(CancellationToken token);
}
