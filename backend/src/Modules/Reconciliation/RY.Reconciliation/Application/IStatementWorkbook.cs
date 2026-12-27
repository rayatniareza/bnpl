namespace RY.Reconciliation.Application;

internal interface IStatementWorkbook
{
    Task<string> ReadCsv(Stream input, CancellationToken ct);
    byte[] Template();
    byte[] Export(StatementView statement);
}
