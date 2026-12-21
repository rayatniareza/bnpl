using RY.Ledger.Application;
using RY.Ledger.Contracts;
using RY.Ledger.Domain;
using RY.SharedKernel;

namespace RY.UnitTests;

public sealed class LedgerDomainTests
{
    private static JournalLine Line(string side, long amount) => new(Guid.NewGuid(), null, side, new Money(amount));
    private static AccountView Leaf() => new(Guid.NewGuid(), "1320", "Allowance", null, "Asset", "Credit", null,
        1, true, true, "Active", "IRR", "Optional", null, default, default, 1);
    private static void Reject(string code, Action action) =>
        Assert.Equal("ledger." + code, Assert.Throws<LedgerException>(action).Code);

    [Fact]
    public void Commission_and_receivable_split_preserves_both_sides()
    {
        var entry = new JournalEntry([Line("Debit", 90_000_000), Line("Debit", 30_000_000),
            Line("Credit", 114_000_000), Line("Credit", 6_000_000)], "IRR");
        Assert.Equal(new Money(120_000_000), entry.Debit);
        Assert.Equal(entry.Debit, entry.Credit);
    }

    [Fact]
    public void Reversal_is_a_full_inversion_including_party_and_reference()
    {
        var random = new Random(4004);
        for (var i = 0; i < 100; i++)
        {
            var amount = random.NextInt64(1, long.MaxValue);
            var debit = Line("Debit", amount) with { PartyId = Guid.NewGuid(), BusinessReferenceType = "Sale", BusinessReferenceId = "A" };
            var credit = Line("Credit", amount);
            var original = new JournalEntry([debit, credit], "IRR");
            var reversal = original.Reverse();
            Assert.Equal(debit with { Direction = "Credit" }, reversal.Lines[0]);
            Assert.Equal(credit with { Direction = "Debit" }, reversal.Lines[1]);
            Assert.Equal(debit, original.Lines[0]);
            Assert.Equal(Money.FromToman(0), original.Debit - reversal.Credit);
        }
    }

    [Fact]
    public void Draft_is_not_a_posting()
    {
        var draft = new JournalEntry([Line("Debit", 1), Line("Credit", 2)], "IRR", draft: true);
        Reject("unbalanced", () => new JournalEntry(draft.Lines, "IRR"));
        Reject("line_count", () => new JournalEntry([Line("Debit", 1)], "IRR"));
        Reject("currency", () => new JournalEntry(draft.Lines, "USD"));
        Reject("overflow", () => new JournalEntry([Line("Debit", long.MaxValue), Line("Debit", 1), Line("Credit", 1)], "IRR"));
    }

    [Theory]
    [InlineData("Debit", 0, "amount")]
    [InlineData("Credit", -1, "amount")]
    [InlineData("Both", 1, "direction")]
    public void Invalid_lines_fail_before_balancing(string direction, long amount, string code) =>
        Reject(code, () => new JournalEntry([Line(direction, amount), Line("Credit", 1)], "IRR"));

    [Theory]
    [InlineData("9223372036854775808")]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("1.2")]
    [InlineData("1e2")]
    [InlineData("1\0")]
    public void Invalid_wire_magnitudes_are_not_rounded_or_truncated(string value) =>
        Reject("amount", () => JournalLine.Parse(value, "IRR"));

    [Fact]
    public void Exact_wire_and_contra_normal_signs()
    {
        Assert.Equal(new Money(long.MaxValue), JournalLine.Parse("9223372036854775807", "IRR"));
        Reject("currency", () => JournalLine.Parse("10", "USD"));
        Assert.Equal(new Money(-3), AccountingRules.NormalBalance(Leaf().NormalBalance, new(5), new(2)));
        Assert.Equal(new Money(3), AccountingRules.NormalBalance("Debit", new(5), new(2)));
    }

    [Fact]
    public void Hierarchy_is_acyclic_and_only_leaves_are_postable()
    {
        var parent = Leaf() with { IsPosting = false };
        var id = Guid.NewGuid();
        Assert.Equal(2, AccountingRules.Level(id, "Asset", [parent]));
        Reject("cycle", () => AccountingRules.Level(id, "Asset", [parent, parent]));
        Reject("cycle", () => AccountingRules.Level(parent.Id, "Asset", [parent]));
        Reject("invalid_parent", () => AccountingRules.Level(id, "Asset", [Leaf()]));
        Reject("non_posting", () => AccountingRules.CheckAccount(parent, null));
        Reject("account_disabled", () => AccountingRules.CheckAccount(Leaf() with { Status = "Inactive" }, null));
        Reject("account_disabled", () => AccountingRules.CheckAccount(Leaf() with { Status = "Suspended" }, null));
    }

    [Fact]
    public void Party_policy_is_independent_of_normal_side()
    {
        var customer = new PartyView(Guid.NewGuid(), "Customer", "Orders", "one", "fixture", "Active", default);
        var control = Leaf() with { PartyPolicy = "Required", PartyType = "Customer" };
        AccountingRules.CheckAccount(control, customer);
        AccountingRules.CheckAccount(Leaf(), null);
        Reject("party_required", () => AccountingRules.CheckAccount(control, null));
        Reject("incompatible_party", () => AccountingRules.CheckAccount(control, customer with { PartyType = "Merchant" }));
        Reject("incompatible_party", () => AccountingRules.CheckAccount(control, customer with { Status = "Suspended" }));
        Reject("incompatible_party", () => AccountingRules.CheckAccount(Leaf() with { PartyPolicy = "Prohibited" }, customer));
    }

    [Fact]
    public void Period_is_half_open_and_closed_means_closed()
    {
        var start = new DateOnly(2026, 1, 1);
        var period = new PeriodView(Guid.NewGuid(), "A", "Test", start, start.AddDays(1), "Open", default, Guid.NewGuid(), null, null, 1);
        AccountingRules.CheckPeriod(period, start);
        Reject("period_missing", () => AccountingRules.CheckPeriod(period, start.AddDays(1)));
        Reject("period_missing", () => AccountingRules.CheckPeriod(period, start.AddDays(-1)));
        Reject("period_closed", () => AccountingRules.CheckPeriod(period with { Status = "Closed" }, start));
    }

    [Theory]
    [InlineData("Posted")]
    [InlineData("Rejected")]
    public void Only_another_operator_can_decide_pending_journals(string decision)
    {
        var maker = Guid.NewGuid();
        var checker = Guid.NewGuid();
        JournalEntry.CheckTransition("Draft", "PendingApproval", maker, maker);
        JournalEntry.CheckTransition("PendingApproval", decision, maker, checker);
        JournalEntry.CheckTransition("Draft", "Cancelled", maker, maker);
        Reject("maker_checker", () => JournalEntry.CheckTransition("PendingApproval", decision, maker, maker));
        Reject("not_maker", () => JournalEntry.CheckTransition("Draft", "Draft", maker, checker));
        Reject("invalid_state", () => JournalEntry.CheckTransition("Draft", decision, maker, checker));
        Reject("invalid_state", () => JournalEntry.CheckTransition(decision, "Draft", maker, maker));
        Reject("invalid_state", () => JournalEntry.CheckTransition("PendingApproval", "Draft", maker, maker));
    }

    [Fact]
    public void Fingerprints_distinguish_precise_amounts_and_party_allocations()
    {
        var line = new PostingLine(Guid.NewGuid(), "Debit", new Money(9_007_199_254_740_993));
        var original = PostingRules.Fingerprint(line);
        Assert.Equal(original, PostingRules.Fingerprint(line with { }));
        Assert.NotEqual(original, PostingRules.Fingerprint(line with { Amount = line.Amount - new Money(1) }));
        Assert.NotEqual(original, PostingRules.Fingerprint(line with { PartyId = Guid.NewGuid() }));
    }
}
