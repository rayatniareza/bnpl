using Microsoft.EntityFrameworkCore;
using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Credit.Infrastructure;

namespace RY.UnitTests;

public sealed class CreditApplicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Policy = Guid.NewGuid();

    [Fact]
    public void Persistence_maps_the_application_and_history_tables()
    {
        using var db = new CreditDbContext(new DbContextOptionsBuilder<CreditDbContext>().UseNpgsql().Options);
        var application = db.Model.FindEntityType(typeof(CreditApplication));
        var history = db.Model.FindEntityType(typeof(ApplicationHistory));
        Assert.NotNull(application);
        Assert.NotNull(history);
        Assert.Equal("credit", application.GetSchema());
        Assert.Equal("applications", application.GetTableName());
        Assert.Equal("application_history", history.GetTableName());
        Assert.True(application.FindProperty(nameof(CreditApplication.Version))!.IsConcurrencyToken);
        Assert.Contains(application.GetIndexes(), index => index.IsUnique && index.GetFilter()?.Contains("PendingReview") == true);
    }

    [Fact]
    public void Approved_application_can_activate_once_and_preserves_assessment_history()
    {
        var application = Pending();
        var priorAssessment = application.RiskAssessmentId;
        var finalAssessment = Guid.NewGuid();
        application.Assign(application.Version, Actor, Actor, Now);
        application.Approve(application.Version, 5_000, 6_000, finalAssessment, null, Guid.NewGuid(), Now);
        var approvedVersion = application.Version;
        var facility = Guid.NewGuid();
        application.Activate(approvedVersion, facility, Actor, Now);

        Assert.Equal(facility, application.FacilityId);
        Assert.Equal(CreditApplicationStatus.Activated, application.Status);
        Assert.Contains(application.History, h => h.RiskAssessmentId == priorAssessment && h.Action == "assessed");
        Assert.Contains(application.History, h => h.RiskAssessmentId == finalAssessment && h.ApprovedAmountRial == 5_000);
        Assert.Throws<CreditApplicationException>(() => application.Activate(approvedVersion, Guid.NewGuid(), Actor, Now));
    }

    [Fact]
    public void Stale_review_and_hard_amount_ceiling_cannot_approve()
    {
        var application = Pending();
        var beforeAssignment = application.Version;
        application.Assign(beforeAssignment, Actor, Actor, Now);
        Assert.Equal("credit.application_version_conflict", Assert.Throws<CreditApplicationException>(() =>
            application.Approve(beforeAssignment, 4_000, 6_000, Guid.NewGuid(), null, Actor, Now)).Code);
        Assert.Equal("credit.approved_amount_out_of_bounds", Assert.Throws<CreditApplicationException>(() =>
            application.Approve(application.Version, 7_000, 6_000, Guid.NewGuid(), null, Actor, Now)).Code);
        Assert.Equal(CreditApplicationStatus.PendingReview, application.Status);
        Assert.Null(application.ApprovedAmountRial);
    }

    [Fact]
    public void Requesting_information_requires_resubmission_without_mutating_the_accepted_terms()
    {
        var application = Pending();
        var selection = application.Selection();
        application.Assign(application.Version, Actor, Actor, Now);
        application.RequestInformation(application.Version, "NEW_INFORMATION", "Update your details.", "Private", Actor, Now);
        Assert.Throws<CreditApplicationException>(() => application.Edit(application.Version, selection with { AmountRial = 1 }, Actor, Now));
        application.Submit(application.Version, null, Policy, Actor, Now.AddMinutes(1));

        Assert.Equal(selection, application.Selection());
        Assert.Equal(Now.AddMinutes(1), application.TermsAcceptedAtUtc);
        Assert.Null(application.InternalNotes);
        Assert.Contains(application.History, h => h.InternalNotes == "Private");
        Assert.Null(application.RiskAssessmentId);
    }

    [Fact]
    public void Rejected_application_cannot_create_a_facility()
    {
        var application = Pending();
        application.Reject(application.Version, "NOT_APPROVED", null, null, Actor, Now);
        Assert.Throws<CreditApplicationException>(() => application.Activate(application.Version, Guid.NewGuid(), Actor, Now));
        Assert.Null(application.FacilityId);
    }

    private static CreditApplication Pending()
    {
        var application = new CreditApplication("RY-CA-00000001", Guid.NewGuid(),
            new(Guid.NewGuid(), Guid.NewGuid(), CreditApplicationType.Individual, null, null, null, 10_000), Actor, Now);
        application.Submit(application.Version, null, Policy, Actor, Now);
        application.Assess(Guid.NewGuid(), 8_000, 9_000, CreditApplicationStatus.PendingReview, null, Actor, Now);
        return application;
    }
}
