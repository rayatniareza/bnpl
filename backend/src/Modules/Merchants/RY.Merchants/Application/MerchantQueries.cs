using RY.Merchants.Contracts;
using RY.Merchants.Domain;

namespace RY.Merchants.Application;

internal sealed class MerchantQueries(IMerchantsStore store) : IMerchantQueries, IMerchantSales, IMerchantPayoutDestination
{
    public async Task<PayoutDestination?> ApprovedAsync(Guid merchantId, DateOnly date, CancellationToken ct)
    {
        if (await store.FindAsync(merchantId, ct) is not { PrimaryBankAccountId: { } id } merchant ||
            !await OperationalRules.IsOperational(store, merchant, date, ct) ||
            await store.ResourceAsync<BankAccount>(merchantId, id, ct) is not { VerificationStatus: Verification.Approved } bank) return null;
        return new(bank.Id, bank.Version);
    }
    public async Task<SalesScope?> ScopeAsync(Guid identityId, Guid merchantId, CancellationToken ct)
    {
        var m = (await store.MembershipsAsync(identityId, ct)).SingleOrDefault(x => x.MerchantId == merchantId && x.Status == MembershipStatus.Active);
        if (m is null) return null;
        var manager = m.Role is MerchantRole.MerchantOwner or MerchantRole.MerchantManager or MerchantRole.BranchManager;
        return new(m.BranchId, manager || m.Role == MerchantRole.Cashier, manager,
            m.Role == MerchantRole.MerchantOwner && m.BranchId is null);
    }

    public async Task<SalesTerms?> QuoteAsync(Guid merchantId, Guid branchId, Guid terminalId, DateOnly date, long grossRial, CancellationToken ct)
    {
        if (await GetTerminalStatus(merchantId, terminalId, date, ct) is not { Operational: true } terminal ||
            terminal.BranchId != branchId || await GetApplicableMerchantContract(merchantId, date, ct) is not { } agreement ||
            await GetMerchantSummary(merchantId, ct) is not { } merchant) return null;
        var terms = agreement.Commission;
        var commission = new Commission(terms.PercentageBasisPoints, terms.FixedAmountRial, terms.MinimumCommissionRial, terms.MaximumCommissionRial);
        var (fee, net) = commission.Calculate(new(grossRial));
        return new(merchant.DisplayName, agreement, fee.AmountRial, net.AmountRial);
    }

    public Task LockForCreditEligibilityAsync(Guid merchantId, CancellationToken ct) =>
        store.LockAsync(merchantId.ToString("D"), ct);
    public async Task<MerchantSummary?> GetMerchantSummary(Guid merchantId, CancellationToken ct) =>
        await store.FindAsync(merchantId, ct) is { } m ? new(m.Id, m.MerchantNumber, m.Profile.DisplayName, m.Profile.MerchantType.ToString(),
            m.Profile.BusinessChannel.ToString(), m.Profile.BusinessCategoryId) : null;

    public async Task<MerchantOperationalStatus?> GetMerchantOperationalStatus(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
        await store.FindAsync(merchantId, ct) is { } m ? new(m.Id, m.Status.ToString(), await OperationalRules.IsOperational(store, m, businessDate, ct)) : null;

    public async Task<MerchantBranchStatus?> GetBranchStatus(Guid merchantId, Guid branchId, DateOnly businessDate, CancellationToken ct)
    {
        var b = await store.ResourceAsync<Branch>(merchantId, branchId, ct);
        if (b is null) return null;
        return new(merchantId, b.Id, b.Status.ToString(), b.Status == ResourceStatus.Active &&
            (await GetMerchantOperationalStatus(merchantId, businessDate, ct))?.Operational == true);
    }

    public async Task<MerchantTerminalStatus?> GetTerminalStatus(Guid merchantId, Guid terminalId, DateOnly businessDate, CancellationToken ct)
    {
        var t = await store.ResourceAsync<Terminal>(merchantId, terminalId, ct);
        if (t is null) return null;
        var branch = await store.ResourceAsync<Branch>(merchantId, t.BranchId, ct);
        return new(merchantId, t.BranchId, t.Id, t.TerminalNumber, t.Status.ToString(), branch is not null &&
            t.Operational(branch, (await GetMerchantOperationalStatus(merchantId, businessDate, ct))?.Operational == true));
    }

    public async Task<MerchantContract?> GetApplicableMerchantContract(Guid merchantId, DateOnly businessDate, CancellationToken ct)
    {
        var contract = await OperationalRules.Applicable(store, merchantId, businessDate, ct);
        if (contract?.OperationalFrom is not { } start) return null;
        var c = contract.CommissionPolicy;
        var s = contract.SettlementPolicy;
        return new(merchantId, contract.Id, contract.ContractNumber, contract.ContractVersion, contract.Dates.EffectiveFrom, contract.Dates.EffectiveTo,
            start, contract.EndedOn, new(c.PercentageBasisPoints, c.FixedAmountRial, c.MinimumCommissionRial, c.MaximumCommissionRial),
            new(s.SettlementFrequency.ToString(), s.SettlementDelayDays, s.SettlementDayOfWeek, s.SettlementDayOfMonth,
                s.MinimumSettlementAmountRial, s.SettlementAccountId, s.SettlementCalendarPolicy.ToString()));
    }

    public async Task<MerchantCommission?> GetCommissionConfiguration(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
        (await GetApplicableMerchantContract(merchantId, businessDate, ct))?.Commission;
    public async Task<MerchantSettlement?> GetSettlementConfiguration(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
        (await GetApplicableMerchantContract(merchantId, businessDate, ct))?.Settlement;
}
