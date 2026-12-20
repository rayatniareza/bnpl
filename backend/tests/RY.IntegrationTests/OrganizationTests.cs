using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string Organizations = Admin + "/organizations";
    private const string Memberships = Me + "/organizations";
    private const string Invitations = Me + "/organization-invitations";
    private const string MatchingNationalId = "0013546783";
    private const string OtherNationalId = "0013546791";

    private DateOnly BusinessDate => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).DateTime);

    private static Task<JsonElement> NewOrganization(HttpClient admin, int number = 1) =>
        Write(admin, Organizations, new
        {
            legalName = $"Synthetic Employer {number}", displayName = $"Test Employer {number}",
            nationalIdentifier = $"1046785217{number}", registrationNumber = $"10000{number}", organizationType = "Company",
            representativeName = "Test Representative", representativeMobile = Mobile,
            province = "Tehran", city = "Tehran", address = "Synthetic employer address"
        });

    private async Task<string> ActivateOrganization(HttpClient admin, JsonElement organization)
    {
        var path = $"{Organizations}/{organization.GetProperty("id")}";
        var submitted = await Write(admin, $"{path}/submit", new { version = organization.GetProperty("version") });
        var activate = new { version = submitted.GetProperty("version") };
        await Problem(await Send(admin, $"{path}/activate", new { version = organization.GetProperty("version") }),
            HttpStatusCode.Conflict, "organization.concurrency_conflict");

        var contract = await Write(admin, $"{path}/contracts", new
        {
            effectiveFrom = BusinessDate.AddDays(-1), effectiveTo = BusinessDate.AddDays(30), maximumEmployees = 100,
            aggregateExposureCeilingRial = "10000000", defaultEmployeeCeilingRial = "100000",
            guaranteeType = "None", repaymentResponsibility = "Employee", fundingResponsibility = "Platform"
        });
        var contractPath = $"{path}/contracts/{contract.GetProperty("id")}";
        var approved = await Write(admin, $"{contractPath}/approve", new { version = contract.GetProperty("concurrencyVersion") });
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        var active = await Write(admin, $"{contractPath}/activate", new { version = approved.GetProperty("concurrencyVersion") });
        Assert.Equal("Active", active.GetProperty("status").GetString());
        Assert.Equal("Active", (await Write(admin, $"{path}/activate", activate)).GetProperty("status").GetString());
        return path;
    }

    private object EmployeeInput(string number, string mobile = Mobile, string nationalId = MatchingNationalId) => new
    {
        employeeNumber = number, firstName = "Test", lastName = "Employee", mobile, nationalId,
        department = "Support", position = "Assistant", employmentStartDate = BusinessDate.AddDays(-1)
    };

    private static async Task ApproveApplication(HttpClient admin, JsonElement application)
    {
        var path = $"{Applications}/{application.GetProperty("id")}";
        await Write(admin, $"{path}/assign");
        foreach (var document in application.GetProperty("documents").EnumerateArray())
            await Write(admin, $"{Admin}/documents/{document.GetProperty("id")}/approve", PhaseThreeReason);
        await Write(admin, $"{path}/approve", PhaseThreeReason);
    }

    [Fact]
    public async Task Program_must_fit_the_active_contract_dates_and_ceilings()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var org = await ActivateOrganization(admin, await NewOrganization(admin));
        var contracts = await admin.GetFromJsonAsync<JsonElement>($"{org}/contracts");
        var contract = Assert.Single(contracts.GetProperty("items").EnumerateArray());
        var from = BusinessDate;
        object Program(DateOnly effectiveFrom, DateOnly effectiveTo, string maximum) => new
        {
            organizationContractId = contract.GetProperty("id"), programCode = "EMPLOYEE", programName = "Test Program",
            defaultEmployeeCeilingRial = "100000", maximumEmployeeCeilingRial = maximum,
            aggregateProgramCeilingRial = "1000000", effectiveFrom, effectiveTo
        };
        var path = $"{org}/programs";
        await Problem(await Send(admin, path, Program(from.AddDays(-2), from.AddDays(10), "200000")), HttpStatusCode.BadRequest);
        await Problem(await Send(admin, path, Program(from, from.AddDays(10), "99999")), HttpStatusCode.BadRequest);
        var program = await Write(admin, path, Program(from, from.AddDays(10), "200000"));
        var active = await Write(admin, $"{path}/{program.GetProperty("id")}/activate", new { version = program.GetProperty("version") });
        Assert.Equal("Active", active.GetProperty("status").GetString());
        Assert.Equal("200000", active.GetProperty("maximumEmployeeCeilingRial").GetString());
    }

    [Fact]
    public async Task Verified_customer_can_link_multiple_employers_but_cannot_claim_someone_elses_membership()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var first = await NewOrganization(admin);
        var second = await NewOrganization(admin, 2);
        Assert.NotEqual(first.GetProperty("organizationNumber").GetString(), second.GetProperty("organizationNumber").GetString());
        var firstPath = await ActivateOrganization(admin, first);
        var secondPath = await ActivateOrganization(admin, second);

        // Existing verified customer for one invite; membership created before registration for the other.
        var newCustomer = await Write(admin, $"{secondPath}/employees", EmployeeInput("0001"));
        Assert.Equal("Unlinked", newCustomer.GetProperty("linkingStatus").GetString());
        using var customer = Browser();
        var application = await Submit(customer);
        Assert.Empty((await customer.GetFromJsonAsync<JsonElement[]>(Invitations))!);
        await ApproveApplication(admin, application);
        var existing = await Write(admin, $"{firstPath}/employees", EmployeeInput("0001"));
        Assert.Equal("PendingCustomerConfirmation", existing.GetProperty("linkingStatus").GetString());
        await Problem(await Send(admin, $"{firstPath}/employees", EmployeeInput("0001")), HttpStatusCode.Conflict);
        var thirdPath = await ActivateOrganization(admin, await NewOrganization(admin, 3));
        var mismatch = await Write(admin, $"{thirdPath}/employees", EmployeeInput("0002", Mobile, OtherNationalId));
        Assert.Equal("Conflict", mismatch.GetProperty("linkingStatus").GetString());
        await Problem(await customer.GetAsync($"{Invitations}/{mismatch.GetProperty("id")}"), HttpStatusCode.NotFound);

        var invites = await customer.GetFromJsonAsync<JsonElement[]>(Invitations);
        Assert.Equal(2, invites!.Length);
        using var otherCustomer = Browser();
        await Login(otherCustomer, "09120000003");
        await Problem(await Send(otherCustomer, $"{Invitations}/{existing.GetProperty("id")}/confirm",
            new { version = existing.GetProperty("version") }), HttpStatusCode.NotFound);
        foreach (var invite in invites)
        {
            var linked = await Write(customer, $"{Invitations}/{invite.GetProperty("id")}/confirm", new { version = invite.GetProperty("version") });
            Assert.Equal("Linked", linked.GetProperty("linkingStatus").GetString());
            Assert.False(linked.TryGetProperty("configuredCeilingRial", out _));
        }
        Assert.Empty((await customer.GetFromJsonAsync<JsonElement[]>(Invitations))!);
        var memberships = await customer.GetFromJsonAsync<JsonElement[]>(Memberships);
        Assert.Equal(2, memberships!.Select(m => m.GetProperty("organizationId").GetGuid()).Distinct().Count());

        var memberId = existing.GetProperty("id").GetGuid();
        var employee = $"{firstPath}/employees/{memberId}";
        await Problem(await admin.GetAsync($"{secondPath}/employees/{memberId}"), HttpStatusCode.NotFound);
        var current = await admin.GetFromJsonAsync<JsonElement>(employee);
        Assert.Equal(application.GetProperty("customerId").GetGuid(), current.GetProperty("customerId").GetGuid());
        var terminated = await Write(admin, $"{employee}/terminate", new { version = current.GetProperty("version"), reason = "Synthetic termination" });
        Assert.Equal("Terminated", terminated.GetProperty("membershipStatus").GetString());
        var history = await admin.GetFromJsonAsync<JsonElement>($"{employee}/history");
        Assert.True(history.GetProperty("total").GetInt32() >= 3);
        var surviving = await customer.GetFromJsonAsync<JsonElement>($"{Memberships}/{newCustomer.GetProperty("id")}");
        Assert.Equal("Active", surviving.GetProperty("membershipStatus").GetString());
    }
}
