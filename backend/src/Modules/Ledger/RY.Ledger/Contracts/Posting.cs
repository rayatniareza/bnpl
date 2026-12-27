using RY.SharedKernel;

namespace RY.Ledger.Contracts;

public sealed class LedgerException(string code, int status = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public sealed record PostingLine(Guid AccountId, string Direction, Money Amount, Guid? PartyId = null,
    string? Description = null, string? BusinessReferenceType = null, string? BusinessReferenceId = null);
public sealed record PostJournalCommand(string SourceModule, string SourceEventType, string SourceReferenceId,
    string IdempotencyKey, DateOnly AccountingDate, string Currency, string Description,
    IReadOnlyList<PostingLine> PostingLines, string? CorrelationId = null, string? ExternalReference = null);
public sealed record ReverseJournalCommand(string SourceModule, Guid JournalEntryId, string IdempotencyKey,
    DateOnly AccountingDate, string Reason, string? CorrelationId = null);
public sealed record PostingResult(Guid JournalEntryId, string JournalNumber, DateTimeOffset PostedAtUtc,
    DateOnly AccountingDate, long TotalDebitRial, long TotalCreditRial, bool IsIdempotentReplay);

/// <summary>Trusted module calls only. Joins an ambient read-committed scope when present;
/// the caller must commit that scope before publishing the result.</summary>
public interface IFinancialPostingService
{
    Task<PostingResult> PostAsync(PostJournalCommand command, CancellationToken ct = default);
}

/// <summary>Development payout guard; holds the Ledger write lock in the caller's transaction.</summary>
public interface IOperatingCashGuard
{
    Task<bool> HoldAsync(string sourceModule, string reference, long amountRial, CancellationToken ct);
    Task ReleaseAsync(string sourceModule, string reference, CancellationToken ct);
    Task<OperatingCashHoldView[]> ActiveHoldsAsync(int page, CancellationToken ct);
    Task<OperatingCashHoldView?> FindAsync(string sourceModule, string reference, CancellationToken ct);
}

public sealed record OperatingCashHoldView(string SourceModule, string Reference, string AmountRial,
    string State, DateTimeOffset CreatedAtUtc);

public interface IJournalReversalService
{
    Task<PostingResult> ReverseAsync(ReverseJournalCommand command, CancellationToken ct = default);
}

public sealed record AccountView(Guid Id, string Code, string Name, string? Description, string AccountType,
    string NormalBalance, Guid? ParentId, int Level, bool IsPosting, bool IsSystem, string Status, string Currency,
    string PartyPolicy, string? PartyType, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version);
public sealed record PartyView(Guid Id, string PartyType, string SourceModule, string ExternalReferenceId,
    string DisplayReference, string Status, DateTimeOffset CreatedAt);
public sealed record PeriodView(Guid Id, string Code, string DisplayName, DateOnly StartDate, DateOnly EndDateExclusive,
    string Status, DateTimeOffset OpenedAt, Guid OpenedBy, DateTimeOffset? ClosedAt, Guid? ClosedBy, int Version);

public interface ILedgerAccountQueryService
{
    Task<AccountView?> FindAsync(string code, CancellationToken ct = default);
}
public interface IFinancialPeriodQueryService
{
    Task<PeriodView?> FindAsync(DateOnly date, CancellationToken ct = default);
}
public interface IFinancialPartyResolver
{
    Task<PartyView> ResolveAsync(string sourceModule, string partyType, string externalReferenceId,
        string displayReference, CancellationToken ct = default);
}
