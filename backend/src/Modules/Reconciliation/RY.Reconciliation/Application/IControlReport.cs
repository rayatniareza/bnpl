namespace RY.Reconciliation.Application;

internal sealed record ControlLine(string Name, string ExpectedRial, string ObservedRial, bool Matches);
internal sealed record ControlSnapshot(DateTimeOffset ObservedAtUtc, string Currency, ControlLine[] Controls,
    long UnappliedEvidenceCount, RY.Credit.Contracts.CreditReconciliationSnapshot CreditIntegrity);
internal interface IControlReport
{
    Task<ControlSnapshot> Get(CancellationToken ct);
}
