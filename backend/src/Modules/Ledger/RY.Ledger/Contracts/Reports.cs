namespace RY.Ledger.Contracts;

public interface IFinancialBalanceQueryService
{
    /// <summary>Supply an account, party or both. AsOf is inclusive by accounting date; null reads the current projection.</summary>
    Task<FinancialBalance?> GetAsync(Guid? accountId, Guid? partyId, DateOnly? asOf, CancellationToken ct = default);
}

/// <summary>Exact integer IRR strings. Signed = debit - credit. Display reverses sign only for credit-normal accounts.</summary>
public sealed record FinancialBalance(Guid? AccountId, Guid? PartyId, DateOnly? AsOf, string DebitRial,
    string CreditRial, string SignedRial, string? NormalBalance, string DisplayRial, string Currency = "IRR");

public interface ILedgerIntegrityService
{
    Task<IntegrityReport> VerifyAsync(CancellationToken ct = default);
}

public sealed record IntegrityReport(Guid Id, DateTimeOffset VerifiedAt, long Accounts, long Journals, long Lines,
    long DiscrepancyCount, IReadOnlyList<IntegrityDiscrepancy> Discrepancies)
{
    public bool Valid => DiscrepancyCount == 0;
}

public sealed record IntegrityDiscrepancy(string Code, Guid? EntityId, Guid? PartyId, string? Expected, string? Actual);
