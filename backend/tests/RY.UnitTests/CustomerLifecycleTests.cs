using System.Text.Json;
using RY.Customers.Application;
using RY.Customers.Domain;

namespace RY.UnitTests;

public sealed class CustomerLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 13, 0, 0, TimeSpan.Zero);
    private static readonly PersonalInfo Person = new("نام", "آزمایشی", "0013546783", new(1991, 3, 21));
    private readonly Customer customer = new(Guid.NewGuid(), "+989120000001", "RY-C-00000001", Now);
    private readonly Guid reviewer = Guid.NewGuid();

    private bool Edit(PersonalInfo person) => customer.Edit(person, null, null, null, null, null, Now);
    private CustomerDocument? Attach(DocumentType type) => customer.Current!.Attach(type, Guid.NewGuid(), "image/png",
        100, "synthetic", customer.IdentityId, Now);

    private KycApplication Assigned()
    {
        Assert.True(Edit(Person));
        Assert.True(customer.Start(Now));
        var a = customer.Current!;
        Assert.NotNull(Attach(DocumentType.NationalCardFront));
        Assert.NotNull(Attach(DocumentType.NationalCardBack));
        Assert.True(a.Submit(Now));
        Assert.True(a.Assign(reviewer, Now));
        customer.Touch(Now);
        return a;
    }

    private KycApplication Approved()
    {
        var a = Assigned();
        foreach (var doc in a.Latest) Assert.True(a.ReviewDocument(reviewer, doc.Id, Review.Approved, null, Now));
        Assert.True(a.Decide(reviewer, Verification.Approved, null, "restricted", Now));
        customer.Touch(Now);
        return a;
    }

    [Fact]
    public void Only_a_complete_draft_with_both_sides_can_be_submitted()
    {
        Assert.NotEqual(customer.IdentityId, customer.Id);
        var initial = Onboarding.For(customer);
        Assert.Equal(20, initial.Percentage);
        Assert.Equal("CompleteProfile", initial.NextAction);
        Assert.Contains("birthDate", initial.MissingFields);
        Assert.True(customer.Start(Now));
        Assert.False(customer.Start(Now));
        var a = customer.Current!;
        Assert.False(a.Submit(Now));
        Assert.False(a.Assign(reviewer, Now));
        Assert.True(Edit(Person));
        Assert.Equal(100, Onboarding.For(customer).Percentage);
        Assert.Equal("UploadDocuments", Onboarding.For(customer).NextAction);
        Assert.NotNull(Attach(DocumentType.NationalCardFront));
        Assert.False(a.Submit(Now));
        Assert.NotNull(Attach(DocumentType.NationalCardBack));
        Assert.Equal("Submit", Onboarding.For(customer).NextAction);
        Assert.True(a.Submit(Now));
        customer.Touch(Now);
        Assert.Equal("WaitForReview", Onboarding.For(customer).NextAction);
        Assert.False(a.Submit(Now));
        Assert.False(Edit(Person with { FirstName = "دیگر" }));
        Assert.Null(Attach(DocumentType.NationalCardFront));
        Assert.False(a.Decide(reviewer, Verification.Rejected, "reason", null, Now));
    }

    [Fact]
    public void Review_is_exclusive_reasoned_and_final()
    {
        var a = Assigned();
        var other = Guid.NewGuid();
        Assert.False(a.Assign(other, Now));
        Assert.False(a.Decide(other, Verification.Rejected, "invalid", null, Now));
        Assert.False(a.Decide(reviewer, Verification.Rejected, " ", null, Now));
        Assert.False(a.Decide(reviewer, Verification.ChangesRequested, null, "not public", Now));
        Assert.False(a.ReviewDocument(other, a.Latest[0].Id, Review.Approved, null, Now));
        Assert.False(a.ReviewDocument(reviewer, a.Latest[0].Id, Review.Rejected, null, Now));
        Assert.True(a.ReviewDocument(reviewer, a.Latest[0].Id, Review.Approved, null, Now));
        Assert.False(a.Decide(reviewer, Verification.Approved, null, null, Now));
        Assert.True(a.Decide(reviewer, Verification.Rejected, "retry", "restricted", Now));
        Assert.False(a.Decide(reviewer, Verification.ChangesRequested, "retry", null, Now));
        customer.Touch(Now);
        Assert.True(customer.Start(Now));
        Assert.Equal(2, customer.Current!.ApplicationVersion);
        Assert.Equal(Verification.Rejected, a.Status);
    }

    [Fact]
    public void Replacement_is_required_and_preserves_prior_decision_and_object()
    {
        var a = Assigned();
        var original = a.Latest[0];
        Assert.True(a.ReviewDocument(reviewer, original.Id, Review.ReplacementRequested, "replace", Now));
        Assert.True(a.Decide(reviewer, Verification.ChangesRequested, "replace", "restricted", Now));
        customer.Touch(Now);
        Assert.True(customer.Start(Now));
        var next = customer.Current!;
        Assert.False(next.Submit(Now));
        var fresh = Attach(DocumentType.NationalCardFront)!;
        Assert.Equal(2, fresh.Version);
        Assert.NotEqual(original.StorageKey, fresh.StorageKey);
        Assert.Equal(Review.ReplacementRequested, original.ReviewStatus);
        Assert.True(next.Submit(Now));
        var history = KycView.HistoryFor(customer, self: true);
        Assert.Equal("replace", history[1].CustomerVisibleMessage);
        Assert.DoesNotContain("restricted", JsonSerializer.Serialize(history));
        Assert.DoesNotContain("InternalReviewNotes", JsonSerializer.Serialize(history));
        Assert.DoesNotContain(Person.NationalId!, JsonSerializer.Serialize(history));
    }

    [Fact]
    public void Material_edit_reopens_verification_without_changing_reviewed_data()
    {
        var approved = Approved();
        Assert.Equal(AccountStatus.Active, customer.Status);
        Assert.Equal(Person.NationalId, customer.VerifiedNationalId);
        Assert.Equal("Completed", Onboarding.For(customer).NextAction);
        Assert.True(Edit(Person));
        Assert.Same(approved, customer.Current);
        Assert.True(Edit(Person with { LastName = "نمونه" }));
        Assert.Equal(Person, approved.Snapshot);
        Assert.Equal(Verification.Approved, approved.Status);
        Assert.Equal(Verification.UnderReview, customer.KycStatus);
        Assert.Equal(AccountStatus.PendingOnboarding, customer.Status);
        Assert.Null(customer.VerifiedNationalId);
        Assert.Null(customer.VerifiedAt);
        Assert.True(customer.Current!.Assign(reviewer, Now));
        Assert.False(customer.Current.Decide(reviewer, Verification.Approved, null, null, Now));
    }

    [Fact]
    public void Suspension_does_not_change_verification_or_skip_onboarding()
    {
        Assert.False(customer.SetSuspended(true, null, Now));
        Assert.True(customer.SetSuspended(true, "temporary", Now));
        Assert.False(customer.Start(Now));
        Assert.False(Edit(Person));
        Assert.False(customer.SetSuspended(true, "again", Now));
        Assert.True(customer.SetSuspended(false, "restored", Now));
        Assert.Equal(AccountStatus.PendingOnboarding, customer.Status);
        Approved();
        Assert.True(customer.SetSuspended(true, "temporary", Now));
        Assert.Equal(Verification.Approved, customer.KycStatus);
        Assert.True(customer.SetSuspended(false, "restored", Now));
        Assert.Equal(AccountStatus.Active, customer.Status);
    }

    [Fact]
    public void Administrative_summary_masks_identity_and_omits_documents()
    {
        Approved();
        var summary = CustomerView.For(customer);
        Assert.NotEqual(customer.Mobile, summary.Mobile);
        Assert.Equal("*******783", summary.NationalId);
        Assert.Null(summary.BirthDate);
        Assert.Empty(summary.Documents);
        Assert.Empty(summary.History);
        Assert.Equal(Person.NationalId, CustomerView.For(customer, sensitive: true).NationalId);
    }
}
