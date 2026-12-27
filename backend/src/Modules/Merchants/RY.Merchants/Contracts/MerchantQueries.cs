namespace RY.Merchants.Contracts;

public interface IMerchantSales
{
    Task<SalesScope?> ScopeAsync(Guid identityId, Guid merchantId, CancellationToken ct);
    Task<SalesTerms?> QuoteAsync(Guid merchantId, Guid branchId, Guid terminalId, DateOnly date, long grossRial, CancellationToken ct);
}

public sealed record SalesScope(Guid? BranchId, bool CanSell, bool CanRefund, bool CanManageClients);
public sealed record SalesTerms(string MerchantName, MerchantContract Agreement, long FeeRial, long NetRial);

public sealed record PayoutDestination(Guid AccountId, long Version);
public interface IMerchantPayoutDestination
{
    Task<PayoutDestination?> ApprovedAsync(Guid merchantId, DateOnly date, CancellationToken ct);
}

public interface IMerchantQueries
{
    /// <summary>Holds the merchant mutation guard until the caller's ambient transaction completes.</summary>
    Task LockForCreditEligibilityAsync(Guid merchantId, CancellationToken ct = default);
    Task<MerchantSummary?> GetMerchantSummary(Guid merchantId, CancellationToken ct = default);
    Task<MerchantOperationalStatus?> GetMerchantOperationalStatus(Guid merchantId, DateOnly businessDate, CancellationToken ct = default);
    Task<MerchantBranchStatus?> GetBranchStatus(Guid merchantId, Guid branchId, DateOnly businessDate, CancellationToken ct = default);
    Task<MerchantTerminalStatus?> GetTerminalStatus(Guid merchantId, Guid terminalId, DateOnly businessDate, CancellationToken ct = default);
    Task<MerchantContract?> GetApplicableMerchantContract(Guid merchantId, DateOnly businessDate, CancellationToken ct = default);
    Task<MerchantCommission?> GetCommissionConfiguration(Guid merchantId, DateOnly businessDate, CancellationToken ct = default);
    Task<MerchantSettlement?> GetSettlementConfiguration(Guid merchantId, DateOnly businessDate, CancellationToken ct = default);
}

public sealed record MerchantSummary(Guid MerchantId, string MerchantNumber, string DisplayName, string MerchantType,
    string BusinessChannel, Guid CategoryId);
public sealed record MerchantOperationalStatus(Guid MerchantId, string Status, bool Operational);
public sealed record MerchantBranchStatus(Guid MerchantId, Guid BranchId, string Status, bool Operational);
public sealed record MerchantTerminalStatus(Guid MerchantId, Guid BranchId, Guid TerminalId, string TerminalNumber, string Status, bool Operational);
public sealed record MerchantCommission(int PercentageBasisPoints, long FixedAmountRial, long? MinimumCommissionRial, long? MaximumCommissionRial);
public sealed record MerchantSettlement(string Frequency, int? DelayDays, DayOfWeek? DayOfWeek, int? DayOfMonth,
    long MinimumAmountRial, Guid? ContractSettlementAccountId, string CalendarPolicy);
public sealed record MerchantContract(Guid MerchantId, Guid ContractId, string ContractNumber, int Version, DateOnly EffectiveFrom,
    DateOnly? EffectiveToExclusive, DateOnly OperationalFrom, DateOnly? EndedOnExclusive, MerchantCommission Commission, MerchantSettlement Settlement);
