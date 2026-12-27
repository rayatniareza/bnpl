namespace RY.Reconciliation.Application;

internal sealed record StatementInput(string Kind, string Csv);
internal sealed record StatementLine(string Reference, string AmountRial, string Currency = "IRR");
internal sealed record StatementCaseView(Guid Id, Guid StatementId, int RowNumber, string Reference, string Status, Guid InvestigatorId,
    string InvestigationReason, string? InvestigationNote, DateTimeOffset InvestigatedAtUtc, Guid? ResolverId, string? ResolutionCode,
    string? ResolutionNote, DateTimeOffset? ResolvedAtUtc);
internal sealed record StatementMatch(int RowNumber, string Reference, string AmountRial, string Currency, string Status, string? VerifiedRial,
    StatementCaseView? Case = null);
internal sealed record StatementView(Guid Id, string Kind, bool Confirmed, StatementMatch[] Rows);
internal sealed record StatementCaseInput(string ReasonCode, string? Note);
internal sealed record StatementCaseHistoryView(string Action, Guid ActorId, string ReasonCode, string? Note, DateTimeOffset AtUtc);
internal interface IStatements
{
    Task<StatementView> Preview(Guid actor, StatementInput input, CancellationToken ct);
    Task<StatementView> Confirm(Guid actor, Guid id, CancellationToken ct);
    Task<StatementView> Read(Guid id, CancellationToken ct);
    Task<long> Unapplied(CancellationToken ct);
    Task<StatementCaseView[]> Cases(string? status, int page, CancellationToken ct);
    Task<StatementCaseView> Investigate(Guid actor, Guid id, int rowNumber, StatementCaseInput input, CancellationToken ct);
    Task<StatementCaseView> Resolve(Guid actor, Guid id, int rowNumber, StatementCaseInput input, CancellationToken ct);
    Task<StatementCaseHistoryView[]> CaseHistory(Guid id, int rowNumber, CancellationToken ct);
}
internal sealed class StatementError(string code, int status = 400) : Exception(code)
{
    public int Status { get; } = status;
}
