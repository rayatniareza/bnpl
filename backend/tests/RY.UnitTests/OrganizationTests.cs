using Microsoft.EntityFrameworkCore;
using RY.Organizations.Application;
using RY.Organizations.Domain;
using RY.Organizations.Infrastructure;

namespace RY.UnitTests;

public sealed class OrganizationTests
{
    private static readonly DateOnly Day = new(2026, 12, 20);
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void OrganizationRequiresReviewAndVerifiedIdentifierCannotBeChanged()
    {
        var profile = new OrganizationProfile { NationalIdentifier = "12345678901" };
        var org = new Organization("RY-O-00000001", profile, Now);
        Assert.False(org.Transition("activate", Now));
        Assert.True(org.Transition("submit", Now));
        Assert.True(org.Transition("activate", Now));
        Assert.Equal(3, org.Version);
        Assert.False(org.Edit(profile with { NationalIdentifier = "22345678901" }, Now));
        Assert.True(org.Transition("suspend", Now));
        Assert.Equal(OrganizationStatus.Suspended, org.Status);
    }

    [Fact]
    public void ApprovedTermsAreImmutableAndEffectivityIsHalfOpen()
    {
        var terms = Terms();
        var contract = new OrganizationAgreement(Guid.NewGuid(), "A1", 1, terms, Now);
        var actor = Guid.NewGuid();
        Assert.False(contract.Transition("activate", actor, Day, Now));
        Assert.True(contract.Transition("approve", actor, Day, Now));
        Assert.False(contract.Edit(terms with { MaximumEmployees = 99 }, Now));
        Assert.True(contract.Transition("activate", actor, Day, Now));
        Assert.False(contract.AppliesOn(Day.AddDays(-1)));
        Assert.True(contract.AppliesOn(Day));
        Assert.False(contract.AppliesOn(Day.AddDays(10)));
        Assert.False(terms.Overlaps(terms with { EffectiveFrom = Day.AddDays(10), EffectiveTo = null }));
        Assert.True(terms.Overlaps(terms with { EffectiveFrom = Day.AddDays(9), EffectiveTo = null }));
        Assert.True(contract.Transition("expire", actor, Day.AddDays(3), Now.AddDays(3)));
        Assert.True(contract.AppliesOn(Day.AddDays(2)));
        Assert.False(contract.AppliesOn(Day.AddDays(3)));
    }

    [Fact]
    public void ProgramMustFitAgreementDatesAndCeilings()
    {
        var terms = new ProgramTerms { EffectiveFrom = Day, EffectiveTo = Day.AddDays(10),
            DefaultEmployeeCeilingRial = 100, MaximumEmployeeCeilingRial = 500, AggregateProgramCeilingRial = 1000 };
        Assert.True(terms.Compatible(Terms()));
        Assert.False((terms with { DefaultEmployeeCeilingRial = 101 }).Compatible(Terms()));
        Assert.False((terms with { AggregateProgramCeilingRial = 1001 }).Compatible(Terms()));
        Assert.False((terms with { EffectiveTo = null }).Compatible(Terms()));
        Assert.False((terms with { EffectiveFrom = Day.AddDays(-1) }).Compatible(Terms()));
    }

    [Fact]
    public void ConfirmationRequiresBothIdentifiersAndTerminationPreservesOwnership()
    {
        var profile = new EmployeeProfile { Mobile = "+989123456789", NationalId = "0013546783" };
        var member = new EmployeeMembership(Guid.NewGuid(), profile, LinkingStatus.PendingCustomerConfirmation, Now);
        var customer = Guid.NewGuid();
        Assert.False(member.Confirm(customer, profile.Mobile, "0013546784", Now));
        Assert.False(member.Confirm(customer, "+989123456788", profile.NationalId, Now));
        Assert.True(member.Confirm(customer, profile.Mobile, profile.NationalId, Now));
        Assert.False(member.Confirm(Guid.NewGuid(), profile.Mobile, profile.NationalId, Now));
        Assert.False(member.Edit(profile with { Mobile = "+989123456788" }, LinkingStatus.Unlinked, Now));
        Assert.True(member.Transition("terminate", LinkingStatus.Linked, Now));
        Assert.False(member.Transition("reactivate", LinkingStatus.Linked, Now));
        Assert.Equal(customer, member.CustomerId);
    }

    [Fact]
    public void EmployeeNormalizationPreservesLeadingZerosAndRejectsRialOverflow()
    {
        var input = new EmployeeInput("\u06f0\u06f0\u06f1", "Name", "Synthetic", "\u06f0912 345 6789", "0013546783", null, null, null, null,
            Guid.NewGuid(), "9223372036854775807");
        Assert.True(OrganizationValidation.TryEmployee(input, null, out var profile, out _));
        Assert.Equal("001", profile.EmployeeNumber);
        Assert.Equal("+989123456789", profile.Mobile);
        Assert.Equal("0013546783", profile.NationalId);
        Assert.Equal(long.MaxValue, profile.ConfiguredCeilingRial);
        Assert.False(OrganizationValidation.TryEmployee(input with { ConfiguredCeilingRial = "9223372036854775808" }, null, out _, out var field));
        Assert.Equal("configuredCeilingRial", field);
    }

    [Fact]
    public void PostgresModelMapsAnIndependentSchemaAndUniqueLiveMemberships()
    {
        using var db = new OrganizationsDbContext(new DbContextOptionsBuilder<OrganizationsDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options);
        var sql = db.Database.GenerateCreateScript();
        Assert.Contains("organizations.employees", sql);
        Assert.Contains("membership_status <> 'Terminated'", sql);
        Assert.Contains("GENERATED ALWAYS AS (national_id) STORED", sql);
        Assert.DoesNotContain("REFERENCES customers.", sql);
        Assert.DoesNotContain("REFERENCES identity.", sql);
    }

    private static AgreementTerms Terms() => new()
    {
        EffectiveFrom = Day, EffectiveTo = Day.AddDays(10), MaximumEmployees = 2,
        DefaultEmployeeCeilingRial = 100, AggregateExposureCeilingRial = 1000
    };
}
