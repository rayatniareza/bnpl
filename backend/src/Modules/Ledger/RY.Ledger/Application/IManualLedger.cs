using RY.Ledger.Contracts;

namespace RY.Ledger.Application;

internal sealed record Operator(Guid Id, string CorrelationId, bool CanApproveReversal);
internal sealed record LedgerFilter(int Page = 1, int PageSize = 20, string? Search = null, string? Status = null,
    string? PartyType = null, bool? IsPosting = null, string? AccountType = null);
internal sealed record LedgerPage<T>(T[] Items, long Total, int Page, int PageSize);
internal sealed record AccountInput(string Code, string Name, string AccountType, string NormalBalance,
    bool IsPosting, Guid? ParentId, string? Description, string PartyPolicy, string? PartyType, string Currency);
internal sealed record AccountEdit(string Name, string? Description, string Status, int Version, string Reason);
internal sealed record AccountChange(int Version, string Name, string? Description, string Status,
    DateTimeOffset ChangedAt, Guid ChangedBy, string? Reason);
internal sealed record PeriodInput(string Code, string DisplayName, DateOnly StartDate, DateOnly EndDateExclusive);
internal sealed record PartyInput(string PartyType, string ExternalReferenceId, string DisplayReference);
internal sealed record JournalInput(string JournalType, DateOnly AccountingDate, string Description, string Currency,
    string? ExternalReference, Guid? CorrectsId, int? Version, LineInput[] Lines);
internal sealed record LineInput(Guid AccountId, Guid? PartyId, string Direction, string AmountRial,
    string Currency, string? Description, string? BusinessReferenceType, string? BusinessReferenceId);
internal sealed record ActionInput(int Version, string? Reason);
internal sealed record ReversalInput(DateOnly AccountingDate, string Reason);
internal sealed record LineView(Guid Id, int LineNumber, Guid AccountId, string AccountCode, string AccountName,
    Guid? PartyId, string Direction, string AmountRial, string Currency, string? Description,
    string? BusinessReferenceType, string? BusinessReferenceId);
internal sealed record JournalView(Guid Id, string JournalNumber, string JournalType, string Status,
    DateOnly AccountingDate, Guid PeriodId, string Description, string Currency, string SourceModule,
    string SourceEventType, string SourceReferenceId, string? ExternalReference, string CorrelationId,
    DateTimeOffset CreatedAt, Guid CreatedBy, DateTimeOffset? SubmittedAt, Guid? SubmittedBy,
    DateTimeOffset? PostedAt, Guid? PostedBy, Guid? ReversalOfId, Guid? CorrectsId, string? DecisionReason,
    Guid? DecidedBy, DateTimeOffset? DecidedAt, int Version, Guid? ReversalId, LineView[] Lines,
    string DebitRial, string CreditRial, bool IsIdempotentReplay = false);
internal sealed record JournalChange(string Status, Guid ActorId, DateTimeOffset At, string? Reason);

internal interface IManualLedger
{
    Task<LedgerPage<AccountView>> AccountsAsync(LedgerFilter filter, CancellationToken ct);
    Task<AccountView> AccountAsync(Guid id, CancellationToken ct);
    Task<AccountChange[]> AccountHistoryAsync(Guid id, CancellationToken ct);
    Task<AccountView> CreateAccountAsync(AccountInput input, Operator actor, CancellationToken ct);
    Task<AccountView> EditAccountAsync(Guid id, AccountEdit input, Operator actor, CancellationToken ct);
    Task<LedgerPage<PartyView>> PartiesAsync(LedgerFilter filter, CancellationToken ct);
    Task<PartyView> PartyAsync(Guid id, CancellationToken ct);
    Task<PartyView> CreatePartyAsync(PartyInput input, Operator actor, CancellationToken ct);
    Task<LedgerPage<PeriodView>> PeriodsAsync(LedgerFilter filter, CancellationToken ct);
    Task<PeriodView> PeriodAsync(Guid id, CancellationToken ct);
    Task<PeriodView> CreatePeriodAsync(PeriodInput input, Operator actor, CancellationToken ct);
    Task<PeriodView> ClosePeriodAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct);
    Task<JournalView> JournalAsync(Guid id, CancellationToken ct);
    Task<JournalChange[]> HistoryAsync(Guid id, CancellationToken ct);
    Task<JournalView> CreateDraftAsync(JournalInput input, string? key, Operator actor, CancellationToken ct);
    Task<JournalView> EditDraftAsync(Guid id, JournalInput input, Operator actor, CancellationToken ct);
    Task<JournalView> SubmitAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct);
    Task<JournalView> ApproveAsync(Guid id, ActionInput input, string key, Operator actor, CancellationToken ct);
    Task<JournalView> RejectAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct);
    Task<JournalView> CancelAsync(Guid id, ActionInput input, Operator actor, CancellationToken ct);
    Task<JournalView> RequestReversalAsync(Guid id, ReversalInput input, string key, Operator actor, CancellationToken ct);
}
