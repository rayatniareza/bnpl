using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string Crm = Admin + "/crm";

    private void AllowCrm(Guid actor, Guid customer, int index = 0) =>
        api.Services.GetRequiredService<IConfiguration>()[$"Crm:CustomerAccess:{actor:D}:{index}"] = customer.ToString("D");

    private static object CrmLookup(string kind, string term, int page = 1, int pageSize = 10) =>
        new { kind, term, purpose = "customer_support", page, pageSize };

    private async Task<(HttpClient Client, Guid Id)> CrmStaff(HttpClient admin, string name, params string[] permissions)
    {
        var password = Password();
        await Write(admin, $"{Admin}/roles", new { name, permissions });
        await Write(admin, $"{Admin}/users", new
        {
            username = name, displayName = name, password, roles = new[] { name }
        });
        var client = Browser(AdminOrigin);
        var identity = await StaffLogin(client, name, password);
        return (client, identity.GetProperty("id").GetGuid());
    }

    private async Task<Guid> CrmCustomer(HttpClient owner, string mobile)
    {
        await Login(owner, mobile);
        await Write(owner, $"{Me}/profile", Profile, HttpMethod.Put);
        return (await owner.GetFromJsonAsync<JsonElement>(Me)).GetProperty("id").GetGuid();
    }

    private static void AssertCrmFields(JsonElement value, params string[] fields) =>
        Assert.Equal(fields.OrderBy(x => x), value.EnumerateObject().Select(x => x.Name).OrderBy(x => x));

    [Fact]
    public async Task Crm_lookup_normalizes_mobile_pages_results_and_never_exposes_unmasked_pii()
    {
        using var owner = Browser();
        var customer = await CrmCustomer(owner, Mobile);
        using var admin = Browser(AdminOrigin);
        var actor = await SuperAdmin(admin);
        AllowCrm(actor.GetProperty("id").GetGuid(), customer);

        foreach (var term in new[] { "09120000001", "+989120000001", "۰۹۱۲۰۰۰۰۰۰۱" })
        {
            var result = await Write(admin, $"{Crm}/customer-lookup", CrmLookup("mobile", term));
            Assert.Equal(1, result.GetProperty("total").GetInt32());
            Assert.Equal(1, result.GetProperty("page").GetInt32());
            Assert.Equal(10, result.GetProperty("pageSize").GetInt32());
            var item = Assert.Single(result.GetProperty("items").EnumerateArray());
            Assert.Equal(customer, item.GetProperty("id").GetGuid());
            AssertCrmFields(item, "id", "customerNumber", "firstName", "lastName", "maskedMobile", "status");
            Assert.DoesNotContain("09120000001", result.GetRawText());
            Assert.DoesNotContain("+989120000001", result.GetRawText());
            Assert.DoesNotContain("0013546783", result.GetRawText());
        }

        var secondPage = await Write(admin, $"{Crm}/customer-lookup", CrmLookup("customerId", customer.ToString("D"), 2, 1));
        Assert.Equal(1, secondPage.GetProperty("total").GetInt32());
        Assert.Equal(2, secondPage.GetProperty("page").GetInt32());
        Assert.Equal(1, secondPage.GetProperty("pageSize").GetInt32());
        Assert.Empty(secondPage.GetProperty("items").EnumerateArray());

        var profile = await admin.GetFromJsonAsync<JsonElement>($"{Crm}/customers/{customer:D}");
        AssertCrmFields(profile, "id", "customerNumber", "firstName", "lastName", "maskedMobile", "status", "createdAt");
        Assert.Equal(customer, profile.GetProperty("id").GetGuid());
        Assert.DoesNotContain("09120000001", profile.GetRawText());
        Assert.DoesNotContain("0013546783", profile.GetRawText());
    }

    [Fact]
    public async Task Crm_allowlist_is_actor_specific_request_time_and_applies_to_root_and_sections()
    {
        using var owner = Browser();
        using var other = Browser();
        var customer = await CrmCustomer(owner, Mobile);
        var otherCustomer = await CrmCustomer(other, "09120000002");
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();

        using (var unconfigured = await admin.GetAsync($"{Crm}/customers/{customer:D}"))
            Assert.False(unconfigured.IsSuccessStatusCode);
        AllowCrm(actor, customer);
        using (var allowed = await admin.GetAsync($"{Crm}/customers/{customer:D}"))
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        foreach (var suffix in new[] { "", "/sections/kyc", "/sections/lending?page=1" })
        {
            using var denied = await admin.GetAsync($"{Crm}/customers/{otherCustomer:D}{suffix}");
            Assert.False(denied.IsSuccessStatusCode);
            Assert.DoesNotContain("09120000002", await denied.Content.ReadAsStringAsync());
        }
        var search = await Write(admin, $"{Crm}/customer-lookup", CrmLookup("customerId", otherCustomer.ToString("D")));
        Assert.Empty(search.GetProperty("items").EnumerateArray());

        var (staff, staffId) = await CrmStaff(admin, "CrmReader", "customers.read", "crm.customers.read");
        using (staff)
        {
            using var denied = await staff.GetAsync($"{Crm}/customers/{customer:D}");
            Assert.False(denied.IsSuccessStatusCode);
            AllowCrm(staffId, customer);
            using var allowed = await staff.GetAsync($"{Crm}/customers/{customer:D}");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }
    }

    [Fact]
    public async Task Crm_requires_base_and_operation_permissions_including_sensitive_mobile_and_sections()
    {
        using var owner = Browser();
        var customer = await CrmCustomer(owner, Mobile);
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var (staff, id) = await CrmStaff(admin, "CrmLookupOnly", "customers.read", "crm.customers.lookup");
        using (staff)
        {
            AllowCrm(id, customer);
            var byId = await Write(staff, $"{Crm}/customer-lookup", CrmLookup("customerId", customer.ToString("D")));
            Assert.Single(byId.GetProperty("items").EnumerateArray());
            await Problem(await Send(staff, $"{Crm}/customer-lookup", CrmLookup("mobile", Mobile)), HttpStatusCode.Forbidden);
            foreach (var suffix in new[] { "", "/sections/kyc", "/sections/lending?page=1" })
                await Problem(await staff.GetAsync($"{Crm}/customers/{customer:D}{suffix}"), HttpStatusCode.Forbidden);
        }

        var (noBase, noBaseId) = await CrmStaff(admin, "CrmNoBase", "crm.customers.lookup", "crm.customers.read");
        using (noBase)
        {
            AllowCrm(noBaseId, customer);
            await Problem(await Send(noBase, $"{Crm}/customer-lookup", CrmLookup("customerId", customer.ToString("D"))), HttpStatusCode.Forbidden);
            await Problem(await noBase.GetAsync($"{Crm}/customers/{customer:D}"), HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Crm_requires_both_section_grants_and_allows_scoped_non_root_access()
    {
        using var owner = Browser();
        var customer = await CrmCustomer(owner, Mobile);
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var path = $"{Crm}/customers/{customer:D}/sections";

        var (kycAgent, kycId) = await CrmStaff(admin, "CrmKycAgent", "customers.read", "crm.customers.read",
            "customers.kyc.read", "crm.customers.kyc_read", "crm.customers.financial_read");
        using (kycAgent)
        {
            AllowCrm(kycId, customer);
            using var kyc = await kycAgent.GetAsync($"{path}/kyc");
            Assert.Equal(HttpStatusCode.OK, kyc.StatusCode);
            await Problem(await kycAgent.GetAsync($"{path}/lending"), HttpStatusCode.Forbidden);
        }

        var (loanAgent, loanId) = await CrmStaff(admin, "CrmLoanAgent", "customers.read", "crm.customers.read",
            "customers.kyc.read", "lending.read", "crm.customers.financial_read");
        using (loanAgent)
        {
            AllowCrm(loanId, customer);
            await Problem(await loanAgent.GetAsync($"{path}/kyc"), HttpStatusCode.Forbidden);
            using var lending = await loanAgent.GetAsync($"{path}/lending");
            Assert.Equal(HttpStatusCode.OK, lending.StatusCode);
        }
    }

    [Fact]
    public async Task Crm_sections_return_only_declared_shapes_and_audit_success_without_pii()
    {
        using var owner = Browser();
        var customer = await CrmCustomer(owner, Mobile);
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        AllowCrm(actor, customer);

        foreach (var (suffix, action) in new[] { ("/sections/kyc", "CustomerKyc"), ("/sections/lending?page=1", "CustomerLending") })
        {
            var correlation = Guid.NewGuid();
            admin.DefaultRequestHeaders.Add("X-Correlation-ID", correlation.ToString());
            var section = await admin.GetFromJsonAsync<JsonElement>($"{Crm}/customers/{customer:D}{suffix}");
            admin.DefaultRequestHeaders.Remove("X-Correlation-ID");
            if (action == "CustomerKyc") AssertCrmFields(section, "status", "asOfUtc");
            else AssertCrmFields(section, "items", "page", "hasMore", "asOfUtc");
            Assert.DoesNotContain("0013546783", section.GetRawText());
            var events = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/audit-events?correlationId={correlation:D}");
            var entry = Assert.Single(events.GetProperty("items").EnumerateArray(), e => e.GetProperty("action").GetString() == action);
            Assert.Equal("Crm", entry.GetProperty("module").GetString());
            Assert.Equal("Succeeded", entry.GetProperty("outcome").GetString());
            Assert.Equal(actor, entry.GetProperty("actorId").GetGuid());
            Assert.Equal(customer, entry.GetProperty("targetId").GetGuid());
            Assert.DoesNotContain(Mobile, entry.GetRawText());
            Assert.DoesNotContain("0013546783", entry.GetRawText());
        }
    }

    [Fact]
    public async Task Crm_lookup_and_profile_audit_success_denial_and_missing_customer()
    {
        using var owner = Browser();
        var customer = await CrmCustomer(owner, Mobile);
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        AllowCrm(actor, customer);
        var missing = Guid.NewGuid();
        AllowCrm(actor, missing, 1);

        async Task CheckAudit(string action, string outcome, Func<Task<HttpResponseMessage>> request, bool success)
        {
            var correlation = Guid.NewGuid();
            admin.DefaultRequestHeaders.Add("X-Correlation-ID", correlation.ToString());
            using var response = await request();
            admin.DefaultRequestHeaders.Remove("X-Correlation-ID");
            Assert.Equal(success, response.IsSuccessStatusCode);
            var events = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/audit-events?correlationId={correlation:D}");
            var entry = Assert.Single(events.GetProperty("items").EnumerateArray(), e => e.GetProperty("action").GetString() == action);
            Assert.Equal("Crm", entry.GetProperty("module").GetString());
            Assert.Equal(outcome, entry.GetProperty("outcome").GetString());
            Assert.Equal(actor, entry.GetProperty("actorId").GetGuid());
            Assert.DoesNotContain(Mobile, entry.GetRawText());
            Assert.DoesNotContain("0013546783", entry.GetRawText());
        }

        await CheckAudit("CustomerLookup", "Succeeded", () => Send(admin, $"{Crm}/customer-lookup", CrmLookup("mobile", Mobile)), true);
        await CheckAudit("CustomerProfile", "Succeeded", () => admin.GetAsync($"{Crm}/customers/{customer:D}"), true);
        await CheckAudit("CustomerProfile", "Denied", () => admin.GetAsync($"{Crm}/customers/{Guid.NewGuid():D}"), false);
        await CheckAudit("CustomerProfile", "NotFound", () => admin.GetAsync($"{Crm}/customers/{missing:D}"), false);
    }
}
