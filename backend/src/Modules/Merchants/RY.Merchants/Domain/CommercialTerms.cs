using RY.SharedKernel;

namespace RY.Merchants.Domain;

internal sealed record Commission(int PercentageBasisPoints, long FixedAmountRial, long? MinimumCommissionRial, long? MaximumCommissionRial)
{
    public void Validate() => Rules.Require(PercentageBasisPoints is >= 0 and <= 10000 && FixedAmountRial >= 0 &&
        MinimumCommissionRial is null or >= 0 && MaximumCommissionRial is null or >= 0 &&
        (MinimumCommissionRial is null || MaximumCommissionRial is null || MinimumCommissionRial <= MaximumCommissionRial), "merchant.invalid_commission");

    public (Money Fee, Money Net) Calculate(Money amount)
    {
        Validate();
        Rules.Require(amount.AmountRial > 0, "merchant.invalid_amount_rial");
        var fee = ((Int128)amount.AmountRial * PercentageBasisPoints + 5000) / 10000 + FixedAmountRial;
        if (MinimumCommissionRial is long minimum && fee < minimum) fee = minimum;
        if (MaximumCommissionRial is long maximum && fee > maximum) fee = maximum;
        Rules.Require(fee <= amount.AmountRial, "merchant.negative_merchant_net");
        var money = new Money(checked((long)fee));
        return (money, amount - money);
    }
}

internal enum SettlementFrequency { Daily, Weekly, Monthly, CustomDelay }
internal enum CalendarPolicy { CalendarDays, BusinessDays }

internal sealed record Settlement(SettlementFrequency SettlementFrequency, int? SettlementDelayDays,
    DayOfWeek? SettlementDayOfWeek, int? SettlementDayOfMonth, long MinimumSettlementAmountRial,
    Guid? SettlementAccountId, CalendarPolicy SettlementCalendarPolicy)
{
    public void Validate()
    {
        var fieldsMatch = SettlementFrequency switch
        {
            SettlementFrequency.Daily => SettlementDelayDays is null && SettlementDayOfWeek is null && SettlementDayOfMonth is null,
            SettlementFrequency.Weekly => SettlementDelayDays is null && SettlementDayOfWeek is DayOfWeek day && Enum.IsDefined(day) && SettlementDayOfMonth is null,
            SettlementFrequency.Monthly => SettlementDelayDays is null && SettlementDayOfWeek is null && SettlementDayOfMonth is >= 1 and <= 31,
            SettlementFrequency.CustomDelay => SettlementDelayDays is >= 1 and <= 365 && SettlementDayOfWeek is null && SettlementDayOfMonth is null,
            _ => false
        };
        Rules.Require(fieldsMatch && MinimumSettlementAmountRial >= 0 && SettlementAccountId != Guid.Empty && Enum.IsDefined(SettlementCalendarPolicy), "merchant.invalid_settlement");
    }
}

internal enum ContractStatus { Draft, PendingApproval, Approved, Active, Expired, Suspended, Terminated }

internal sealed record AgreementDates(DateOnly EffectiveFrom, DateOnly? EffectiveTo)
{
    public void Validate() => Rules.Require(EffectiveFrom != default && (EffectiveTo is null || EffectiveTo > EffectiveFrom), "merchant.invalid_effective_dates");
    public bool Contains(DateOnly date) => date >= EffectiveFrom && (EffectiveTo is null || date < EffectiveTo);
    public bool Overlaps(AgreementDates other) =>
        (EffectiveTo is null || other.EffectiveFrom < EffectiveTo) && (other.EffectiveTo is null || EffectiveFrom < other.EffectiveTo);
}

internal sealed class Agreement : MerchantResource
{
    private Agreement() { }
    public Agreement(Guid merchantId, string number, int contractVersion, AgreementDates dates,
        Commission commission, Settlement settlement, Guid? signedDocumentId, Guid? replacesContractId, DateTimeOffset now)
    {
        Init(merchantId, now); ContractNumber = number; ContractVersion = contractVersion; ReplacesContractId = replacesContractId;
        Apply(dates, commission, settlement, signedDocumentId);
    }

    public string ContractNumber { get; private set; } = null!;
    public int ContractVersion { get; private set; }
    public Guid? ReplacesContractId { get; private set; }
    public AgreementDates Dates { get; private set; } = null!;
    public Commission CommissionPolicy { get; private set; } = null!;
    public Settlement SettlementPolicy { get; private set; } = null!;
    public Guid? SignedDocumentId { get; private set; }
    public ContractStatus Status { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public DateOnly? OperationalFrom { get; private set; }
    public DateOnly? EndedOn { get; private set; }

    public void Edit(AgreementDates dates, Commission commission, Settlement settlement, Guid? signedDocumentId, DateTimeOffset now)
    {
        Rules.State(Status == ContractStatus.Draft, "merchant.contract_immutable");
        Apply(dates, commission, settlement, signedDocumentId); Touch(now);
    }

    private void Apply(AgreementDates dates, Commission commission, Settlement settlement, Guid? document)
    {
        dates.Validate(); commission.Validate(); settlement.Validate();
        Dates = dates; CommissionPolicy = commission; SettlementPolicy = settlement; SignedDocumentId = document;
    }

    public void Submit(DateTimeOffset now)
    {
        Rules.State(Status == ContractStatus.Draft && SignedDocumentId is not null, "merchant.contract_not_ready");
        Status = ContractStatus.PendingApproval; Touch(now);
    }

    public void ReturnToDraft(DateTimeOffset now)
    {
        Rules.State(Status == ContractStatus.PendingApproval, "merchant.invalid_transition");
        Status = ContractStatus.Draft; Touch(now);
    }

    public void Approve(Guid actor, DateTimeOffset now)
    {
        Rules.State(Status == ContractStatus.PendingApproval, "merchant.invalid_transition");
        Status = ContractStatus.Approved; ApprovedBy = actor; ApprovedAt = now; Touch(now);
    }

    public void Activate(DateOnly today, IEnumerable<Agreement> alreadyActivated, DateTimeOffset now)
    {
        Rules.State(Status == ContractStatus.Approved && (Dates.EffectiveTo is null || today < Dates.EffectiveTo), "merchant.invalid_transition");
        // Historical terms cannot become applicable retroactively.
        var operationalFrom = Dates.EffectiveFrom > today ? Dates.EffectiveFrom : today;
        var window = new AgreementDates(operationalFrom, Dates.EffectiveTo);
        Rules.State(!alreadyActivated.Any(x => x.MerchantId == MerchantId && x.Id != Id && x.OperationalWindow is { } existing && existing.Overlaps(window)), "merchant.contract_overlap");
        OperationalFrom = operationalFrom; Status = ContractStatus.Active; Touch(now);
    }

    public void End(ContractStatus target, DateOnly today, DateTimeOffset now)
    {
        Rules.State(target switch
        {
            ContractStatus.Expired => Status == ContractStatus.Active && Dates.EffectiveTo is DateOnly end && end <= today,
            ContractStatus.Suspended => Status == ContractStatus.Active,
            ContractStatus.Terminated => Status is ContractStatus.Active or ContractStatus.Suspended or ContractStatus.Approved,
            _ => false
        }, "merchant.invalid_transition");
        if (EndedOn is null && OperationalFrom is not null) EndedOn = target == ContractStatus.Expired ? Dates.EffectiveTo : today;
        Status = target; Touch(now);
    }

    public AgreementDates? OperationalWindow
    {
        get
        {
            if (OperationalFrom is not { } start) return null;
            var cutoff = EndedOn is { } stop && (Dates.EffectiveTo is null || stop < Dates.EffectiveTo) ? stop : Dates.EffectiveTo;
            return cutoff is null || cutoff > start ? new(start, cutoff) : null;
        }
    }

    public bool Applicable(DateOnly date) => OperationalWindow?.Contains(date) == true;
}
