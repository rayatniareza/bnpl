using Microsoft.EntityFrameworkCore;
using RY.Merchants.Application;
using RY.Merchants.Domain;
using RY.Merchants.Infrastructure;
using RY.SharedKernel;

namespace RY.UnitTests;

public sealed class MerchantDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly Guid Actor = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly RY.Merchants.Domain.Settlement Daily = new(SettlementFrequency.Daily, null, null, null, 0, null, CalendarPolicy.CalendarDays);
    private static readonly Commission FivePercent = new(500, 0, null, null);

    private static Merchant Business(BusinessChannel channel = BusinessChannel.Physical) => new("RY-M-00000001",
        new("Test legal name", "Test store", MerchantType.Individual, channel, "0013546783", null, null, Guid.NewGuid(), "Representative",
            "+989120000001", null, null, null, null, "Tehran", "Tehran", null, "Synthetic test address"), Now);

    private static Branch Physical(Merchant m, bool main = true) => new(m.Id, new("MAIN", "Test branch", BranchType.Physical, null, null, null,
        "Tehran", "Tehran", "Synthetic test branch address", null), main, Now);

    private static Agreement Approved(Guid merchantId, DateOnly start, DateOnly? end, int version = 1, Guid? replaces = null)
    {
        var agreement = new Agreement(merchantId, "RY-MC-00000001", version, new(start, end), FivePercent, Daily, Guid.NewGuid(), replaces, Now);
        agreement.Submit(Now);
        agreement.Approve(Actor, Now);
        return agreement;
    }

    [Fact]
    public void Merchant_activation_requires_review_and_operational_dependencies()
    {
        var merchant = Business();
        Assert.Throws<MerchantRule>(() => merchant.Activate(false, true, Actor, Now));
        merchant.Submit(Now);
        Assert.Throws<MerchantRule>(() => merchant.Activate(false, true, Actor, Now));
        merchant.Verify(Actor, Now);
        Assert.Equal("merchant.activation_prerequisites", Assert.Throws<MerchantRule>(() => merchant.Activate(false, false, Actor, Now)).Code);
        merchant.Activate(false, true, Actor, Now);
        merchant.Suspend(Now.AddDays(1));
        Assert.Equal(MerchantStatus.Suspended, merchant.Status);
        merchant.Activate(true, true, Actor, Now.AddDays(2));
        Assert.Equal(MerchantStatus.Active, merchant.Status);
        Assert.Equal(Now, merchant.ActivatedAt);
    }

    [Fact]
    public void Main_branch_must_be_active_physical_and_owned()
    {
        var m = Business();
        var valid = Physical(m);
        var foreign = Physical(Business());
        foreign.SetStatus(ResourceStatus.Active, Now);
        Assert.False(Branch.MainReady([valid, foreign], m));
        valid.SetStatus(ResourceStatus.Active, Now);
        Assert.True(Branch.MainReady([valid, foreign], m));
        var duplicate = Physical(m);
        duplicate.SetStatus(ResourceStatus.Active, Now);
        Assert.False(Branch.MainReady([valid, duplicate], m));
        Assert.True(Branch.MainReady([], Business(BusinessChannel.Online)));
    }

    [Fact]
    public void Terminal_availability_requires_exact_branch_and_merchant_availability()
    {
        var m = Business();
        var branch = Physical(m);
        var terminal = new Terminal(m.Id, "RY-T-00000001", branch.Id, "Terminal", TerminalType.PhysicalPOS, [], Now);
        Assert.Throws<MerchantRule>(() => terminal.SetStatus(ResourceStatus.Active, branch, true, Now));
        branch.SetStatus(ResourceStatus.Active, Now);
        Assert.Throws<MerchantRule>(() => terminal.SetStatus(ResourceStatus.Active, branch, false, Now));
        terminal.SetStatus(ResourceStatus.Active, branch, true, Now);
        Assert.True(terminal.Operational(branch, true));
        Assert.False(terminal.Operational(branch, false));
        Assert.False(terminal.Operational(Physical(Business()), true));
        branch.SetStatus(ResourceStatus.Suspended, Now);
        Assert.False(terminal.Operational(branch, true));
    }

    [Fact]
    public void Agreement_windows_are_half_open_and_approved_terms_are_immutable()
    {
        var merchant = Business();
        var original = Approved(merchant.Id, Today.AddDays(-3), Today.AddDays(2));
        Assert.Throws<MerchantRule>(() => original.Edit(new(Today, null), new(600, 0, null, null), Daily, null, Now));
        original.Activate(Today, [], Now);
        Assert.False(original.Applicable(Today.AddDays(-1)));
        Assert.True(original.Applicable(Today));
        Assert.False(original.Applicable(Today.AddDays(2)));
        var conflict = Approved(merchant.Id, Today.AddDays(1), null);
        Assert.Equal("merchant.contract_overlap", Assert.Throws<MerchantRule>(() => conflict.Activate(Today, [original], Now)).Code);
        var replacement = Approved(merchant.Id, Today.AddDays(2), null, 2, original.Id);
        replacement.Activate(Today, [original], Now);
        Assert.Equal(original.ContractNumber, replacement.ContractNumber);
        Assert.Equal(2, replacement.ContractVersion);
        Assert.Equal(original.Id, replacement.ReplacesContractId);
        original.End(ContractStatus.Expired, Today.AddDays(2), Now.AddDays(2));
        Assert.True(original.Applicable(Today.AddDays(1)));
        Assert.True(replacement.Applicable(Today.AddDays(2)));
    }

    [Theory]
    [InlineData(40000000, 500, 0, null, null, 2000000)]
    [InlineData(1, 5000, 0, null, null, 1)]
    [InlineData(3, 2500, 2, null, null, 3)]
    [InlineData(1000, 100, 2, 20, null, 20)]
    [InlineData(1000, 900, 2, null, 20, 20)]
    [InlineData(long.MaxValue, 10000, 0, null, null, long.MaxValue)]
    [InlineData(long.MaxValue, 10000, long.MaxValue, null, 10, 10)]
    public void Commission_uses_exact_rounded_and_clamped_IRR(long amount, int bps, long fixedFee, int? minimum, int? maximum, long expected)
    {
        var (fee, net) = new Commission(bps, fixedFee, minimum, maximum).Calculate(new Money(amount));
        Assert.Equal(expected, fee.AmountRial);
        Assert.Equal(amount - expected, net.AmountRial);
    }

    [Fact]
    public void Commission_rejects_bad_configurations_and_out_of_range_net_without_overflow()
    {
        var error = Assert.Throws<MerchantRule>(() => new Commission(10000, long.MaxValue, null, null).Calculate(new Money(long.MaxValue)));
        Assert.Equal("merchant.negative_merchant_net", error.Code);
        Assert.Throws<MerchantRule>(() => new Commission(20, 0, 5, 2).Validate());
        Assert.Throws<MerchantRule>(() => new Commission(10001, 0, null, null).Validate());
        Assert.Throws<MerchantRule>(() => FivePercent.Calculate(new Money(0)));
        Assert.Throws<MerchantRule>(() => Rules.Rial("9223372036854775808"));
    }

    [Fact]
    public void Settlement_configuration_rejects_incompatible_fields_and_uses_Tehran_date()
    {
        Daily.Validate();
        (Daily with { SettlementFrequency = SettlementFrequency.Weekly, SettlementDayOfWeek = DayOfWeek.Saturday }).Validate();
        (Daily with { SettlementFrequency = SettlementFrequency.Monthly, SettlementDayOfMonth = 31 }).Validate();
        (Daily with { SettlementFrequency = SettlementFrequency.CustomDelay, SettlementDelayDays = 30 }).Validate();
        Assert.Throws<MerchantRule>(() => (Daily with { SettlementDayOfWeek = DayOfWeek.Saturday }).Validate());
        Assert.Throws<MerchantRule>(() => (Daily with { SettlementFrequency = SettlementFrequency.Monthly, SettlementDayOfMonth = 32 }).Validate());
        Assert.Throws<MerchantRule>(() => (Daily with { SettlementFrequency = SettlementFrequency.CustomDelay }).Validate());
        Assert.Equal(Today.AddDays(1), BusinessDates.From(Now.AddHours(20)));
    }

    [Fact]
    public void Iranian_identifiers_preserve_leading_zeros_and_apply_distinct_validators()
    {
        Assert.Equal("0013546783", Rules.Identifier("۰۰۱۳۵۴۶۷۸۳", MerchantType.Individual));
        Assert.Equal("12345678906", Rules.Identifier("12345678906", MerchantType.LegalEntity));
        Assert.Throws<MerchantRule>(() => Rules.Identifier("0013546783", MerchantType.LegalEntity));
        Assert.Throws<MerchantRule>(() => Rules.Identifier("12345678906", MerchantType.Individual));
        Assert.Throws<MerchantRule>(() => Rules.Identifier("12345678900", MerchantType.LegalEntity));
    }

    [Fact]
    public void Account_destination_changes_only_after_explicit_approval_and_remains_masked()
    {
        var m = Business();
        const string iban = "IR850123456789012345678901";
        var account = new BankAccount(m.Id, "Synthetic owner", "Synthetic bank", "ir85 ۰۱۲۳ ۴۵۶۷ ۸۹۰۱ ۲۳۴۵ ۶۷۸۹ ۰۱", "00012345", true, Actor, Now);
        Assert.Equal(iban, account.Iban);
        Assert.Throws<MerchantRule>(() => Rules.Iban("IR850123456789012345678900"));
        Assert.Throws<MerchantRule>(() => m.SetPrimary(account, Now));
        account.Review(true, Actor, Now);
        Assert.Throws<MerchantRule>(() => Business().SetPrimary(account, Now));
        m.SetPrimary(account, Now);
        Assert.True(BankView.From(account, m.PrimaryBankAccountId).IsPrimary);
        Assert.EndsWith("8901", BankView.From(account, m.PrimaryBankAccountId).Iban);
        Assert.DoesNotContain(iban, BankView.From(account, m.PrimaryBankAccountId).Iban);
        Assert.Throws<MerchantRule>(() => account.Review(false, Actor, Now));
    }

    [Fact]
    public void Final_owner_cannot_be_removed_and_branch_permissions_are_explicit()
    {
        var m = Business();
        var owner = new Membership(m.Id, Actor, "owner", null, MerchantRole.MerchantOwner, null, Now);
        Assert.Throws<MerchantRule>(() => owner.Change(MerchantRole.MerchantManager, null, false, Now));
        Assert.Throws<MerchantRule>(() => owner.SetStatus(MembershipStatus.Suspended, false, Now));
        owner.SetStatus(MembershipStatus.Suspended, true, Now);
        var branch = Physical(m);
        Assert.Throws<MerchantRule>(() => new Membership(m.Id, Actor, "cashier", null, MerchantRole.Cashier, null, Now));
        var cashier = new Membership(m.Id, Actor, "cashier", null, MerchantRole.Cashier, branch.Id, Now);
        Assert.True(cashier.AllowsBranch(branch.Id));
        Assert.False(cashier.AllowsBranch(Guid.NewGuid()));
        Assert.True(MerchantPermissions.Allows(cashier.Role, "terminals.read"));
        Assert.False(MerchantPermissions.Allows(cashier.Role, "terminals.manage"));
        Assert.False(MerchantPermissions.Allows(MerchantRole.MerchantOwner, "merchants.approve"));
    }

    [Fact]
    public void PostgreSQL_model_enforces_sequence_and_ownership_constraints()
    {
        using var db = new MerchantsDbContext(new DbContextOptionsBuilder<MerchantsDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=model_only").Options);
        var sql = db.Database.GenerateCreateScript();
        Assert.Contains("CREATE SEQUENCE merchants.merchant_number", sql);
        Assert.Contains("UNIQUE INDEX", sql);
        Assert.Contains("WHERE is_main_branch", sql);
        Assert.Contains("FOREIGN KEY (merchant_id, branch_id) REFERENCES merchants.branches", sql);
        Assert.Contains("merchants.document_objects", sql);
    }
}
