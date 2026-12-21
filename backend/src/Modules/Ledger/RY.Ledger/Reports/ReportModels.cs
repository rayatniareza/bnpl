using RY.Ledger.Contracts;

namespace RY.Ledger.Application.Reports;

internal enum ReportKind { JournalList, Journals, GeneralLedger, PartyStatement, TrialBalance }

internal sealed record ReportFilter(DateOnly? From = null, DateOnly? To = null, Guid? AccountId = null,
    Guid? PartyId = null, string? Search = null, int Page = 1, int PageSize = 25,
    bool ReversalsOnly = false, string Sort = "date", bool Descending = true, string? Status = null, string? JournalType = null)
{
    public bool Valid(ReportKind kind) => !(From > To) && Page > 0 && PageSize is >= 1 and <= 100 &&
        Search is not { Length: > 150 } && Search?.Contains('\0') != true && Sort is "date" or "posted" or "number" &&
        (kind is ReportKind.Journals or ReportKind.JournalList || !ReversalsOnly) && AccountId != Guid.Empty && PartyId != Guid.Empty &&
        Status is not { Length: > 50 } && JournalType is not { Length: > 100 } &&
        Status?.Contains('\0') != true && JournalType?.Contains('\0') != true &&
        (kind != ReportKind.GeneralLedger || AccountId.HasValue) && (kind != ReportKind.PartyStatement || PartyId.HasValue);
}

internal sealed record Dashboard(long Accounts, long Journals, long Pending, string DebitRial, string CreditRial,
    string DifferenceRial, string? PeriodStatus, DateTimeOffset? LastVerifiedAt, bool? LastValid, string Currency = "IRR");

internal sealed record ReportPage(IReadOnlyList<ReportRow> Items, long Total, int Page, int PageSize,
    string OpeningRial, string DebitRial, string CreditRial, string ClosingRial, string DifferenceRial,
    bool Balanced, string OpeningDebitRial, string OpeningCreditRial, string ClosingDebitRial, string ClosingCreditRial,
    string Currency = "IRR");

internal sealed record ReportRow(string DebitRial, string CreditRial, Guid? JournalId, string? JournalNumber,
    string? JournalType, string? Status, DateOnly? AccountingDate, DateTimeOffset? PostedAt, string? Description,
    string? SourceModule, string? SourceEventType, string? SourceReferenceId, string? ExternalReference,
    Guid? ReversalOfId, Guid? ReversalId, Guid? AccountId, string? AccountCode, string? AccountName,
    Guid? PartyId, int? LineNumber, string? RunningRial, string? BusinessReferenceId, string? BusinessReferenceType,
    string? OpeningDebitRial, string? OpeningCreditRial, string? ClosingDebitRial, string? ClosingCreditRial,
    int? Version, Guid? CreatedBy, DateTimeOffset? CreatedAt)
{
    public Guid? Id => JournalId;
}

internal sealed record RebuildResult(IntegrityReport Before, IntegrityReport After);

internal interface IReportReader
{
    const int ExportLimit = 10000;
    Task<Dashboard> DashboardAsync(CancellationToken ct);
    Task<ReportPage> ReadAsync(ReportKind kind, ReportFilter filter, bool export, CancellationToken ct);
    Task<IntegrityReport?> LatestAsync(CancellationToken ct);
    Task<RebuildResult> RebuildAsync(CancellationToken ct);
}
