using System.Security.Cryptography;
using RY.Identity.Application;
using RY.Identity.Domain;
using RY.Identity.Infrastructure;

namespace RY.UnitTests;

public sealed class IdentityTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Theory]
    [InlineData("09120000001")]
    [InlineData("۰۹۱۲ ۰۰۰ ۰۰۰۱")]
    [InlineData("٠٩١٢-٠٠٠-٠٠٠١")]
    [InlineData(" +98 912 000 0001 ")]
    [InlineData("989120000001")]
    [InlineData("00989120000001")]
    public void Mobile_formats_share_one_identity_and_quota(string raw) =>
        Assert.Equal("+989120000001", IranianMobile.Normalize(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("+9809120000001")]
    [InlineData("02100000000")]
    [InlineData("0912000000")]
    [InlineData("091200000010")]
    [InlineData("09120000a01")]
    [InlineData("+449120000001")]
    public void Invalid_mobile_does_not_create_identity(string? raw) => Assert.Null(IranianMobile.Normalize(raw));

    private static Challenge Issued(byte[] key)
    {
        var challenge = new Challenge { Mobile = "+989120000001", Source = "source", CreatedAt = Now,
            ExpiresAt = Now.AddMinutes(2), WrappedKey = [] };
        challenge.Issue("012345", key, "encrypted");
        return challenge;
    }

    [Fact]
    public void Otp_is_bound_to_challenge_and_key_and_consumed_once()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var challenge = Issued(key);
        Assert.False(challenge.Digest.SequenceEqual(Issued(key).Digest));
        Assert.Equal("otp.invalid", challenge.Verify("012345", RandomNumberGenerator.GetBytes(32), Now, 5));
        Assert.Null(challenge.Verify(IranianMobile.Digits("۰۱۲٣٤٥"), key, Now, 5));
        Assert.Equal(Now, challenge.ConsumedAt);
        Assert.Null(challenge.Delivery);
        Assert.Equal("otp.invalid", challenge.Verify("012345", key, Now, 5));
    }

    [Fact]
    public void Otp_expires_at_deadline_and_resend_closes_previous_code()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var challenge = Issued(key);
        Assert.Equal("otp.expired", challenge.Verify("012345", key, challenge.ExpiresAt, 5));
        var previous = Issued(key);
        previous.Close(Now);
        Assert.Null(previous.Delivery);
        Assert.Equal("otp.invalid", previous.Verify("012345", key, Now, 5));
    }

    [Fact]
    public void Invalidating_a_pending_submission_prevents_activation()
    {
        var challenge = Issued(RandomNumberGenerator.GetBytes(32));
        challenge.ReserveSubmission();
        Assert.True(challenge.PendingSubmission);
        Assert.NotNull(challenge.ClosedAt);
        challenge.Close(Now.AddSeconds(1));
        Assert.False(challenge.PendingSubmission);
        Assert.Throws<InvalidOperationException>(challenge.ActivateSubmission);
    }

    [Fact]
    public void Last_failed_attempt_exhausts_challenge_even_for_a_later_correct_code()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var challenge = Issued(key);
        Assert.Equal("otp.invalid", challenge.Verify("123456", key, Now, 2));
        Assert.Equal("otp.rate_limited", challenge.Verify("123456", key, Now, 2));
        Assert.Equal("otp.invalid", challenge.Verify("012345", key, Now, 2));
        Assert.Equal(2, challenge.Attempts);
        Assert.Null(challenge.ConsumedAt);
        Assert.Null(challenge.Delivery);
    }

    [Fact]
    public void Session_requires_idle_and_absolute_liveness_and_no_revocation()
    {
        var idle = TimeSpan.FromMinutes(15);
        var session = new Session { Scheme = "Admin", Device = "Browser", IpAddress = "", CreatedAt = Now,
            LastSeenAt = Now, ExpiresAt = Now.AddHours(1) };
        Assert.True(session.Active(Now, idle));
        Assert.False(session.Active(Now + idle, idle));
        session.LastSeenAt = session.ExpiresAt.AddMinutes(-1);
        Assert.False(session.Active(session.ExpiresAt, idle));
        session.RevokedAt = session.LastSeenAt;
        Assert.False(session.Active(session.LastSeenAt, idle));
    }

    [Fact]
    public void Policies_have_unique_codes_and_localized_descriptions()
    {
        Assert.Equal(Permissions.All.Length, Permissions.All.Distinct().Count());
        Assert.All(Permissions.Catalog, p =>
        {
            Assert.NotEmpty(p.Name);
            Assert.NotEmpty(p.Description);
        });
        Assert.Equal(24, Permissions.Defaults.Count);
        Assert.DoesNotContain("settlement.approve", Permissions.Defaults["SettlementOperator"]);
        Assert.Contains("lending.read", Permissions.Defaults["LendingOfficer"]);
        Assert.Contains("payments.inquire", Permissions.Defaults["PaymentOperator"]);
        Assert.All(new[] { "ProductManager", "RiskManager", "CreditOfficer", "CreditApprover", "CreditAuditor" },
            name => Assert.True(Permissions.Defaults.ContainsKey(name), $"Missing phase 005 role: {name}"));
        Assert.All(Permissions.Defaults.Values, grants => Assert.True(Permissions.MayDelegate(Permissions.All, grants)));
        Assert.Equal(Permissions.All, Permissions.Defaults[Permissions.Root]);
    }

    [Fact]
    public void Finance_grants_are_opt_in_and_makers_cannot_check()
    {
        var defaults = Permissions.Defaults;
        Assert.Equal(Permissions.Root, Assert.Single(defaults, role => role.Value.Contains("finance.balances.rebuild")).Key);
        var read = defaults["FinancialViewer"];
        Assert.Equal(5, read.Length);
        Assert.All(read, code => Assert.EndsWith(".read", code));
        Assert.Equal(["finance.journals.create", "finance.journals.submit", "finance.reversals.request"],
            defaults["Accountant"].Except(read));
        Assert.Equal(["finance.journals.approve", "finance.journals.reject", "finance.reversals.approve"],
            defaults["FinancialApprover"].Except(read));
        Assert.Equal(["finance.reports.export", "finance.integrity.read"], defaults["FinancialAuditor"].Except(read));
        Assert.DoesNotContain(defaults["FinanceManager"].Except(read), p => p.StartsWith("finance.journals.") || p.StartsWith("finance.reversals."));
        foreach (var role in new[] { "Administrator", "CustomerSupport", "OperationsOfficer", "KycReviewer", "Auditor" })
            Assert.DoesNotContain(defaults[role], grant => grant.StartsWith("finance."));
    }

    [Fact]
    public void Support_cannot_review_escalate_or_claim_unknown_permissions()
    {
        var support = Permissions.Defaults["CustomerSupport"];
        Assert.True(Permissions.MayDelegate(support, ["customers.read"]));
        Assert.False(Permissions.MayDelegate(support, ["customers.read", "customers.kyc.approve"]));
        Assert.False(Permissions.MayDelegate(support, [Permissions.ManageRoles]));
        Assert.False(Permissions.MayDelegate(["unknown"], ["unknown"]));
        Assert.False(Permissions.MayDelegate(Permissions.Defaults["Administrator"], Permissions.All));
    }

    [Fact]
    public void Last_active_root_is_protected_but_another_can_be_removed()
    {
        Assert.True(Permissions.RemovesLastRoot(true, false, 1));
        Assert.False(Permissions.RemovesLastRoot(true, true, 1));
        Assert.False(Permissions.RemovesLastRoot(false, false, 1));
        Assert.False(Permissions.RemovesLastRoot(true, false, 2));
    }

    [Fact]
    public void Invalid_security_configuration_fails_closed()
    {
        Assert.True(new OtpSettings().Valid);
        Assert.False(new OtpSettings { Length = 4 }.Valid);
        Assert.False(new OtpSettings { CooldownSeconds = 0 }.Valid);
        Assert.False(new OtpSettings { MaxAttempts = 0 }.Valid);
        Assert.False(new SessionSettings { AdminIdleMinutes = 0 }.Valid);
        Assert.Equal(2, Outcome.RateLimit("otp.rate_limited", 1.1).Retry);
    }
}
