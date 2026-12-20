using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string Merchants = Admin + "/merchants";
    private const string Portal = "/api/v1/merchant";
    private const string SyntheticIban = "IR850123456789012345678901";
    private static readonly object PhaseThreeReason = new { reason = "Synthetic review" };

    private async Task<JsonElement> NewMerchant(HttpClient admin, bool second = false)
    {
        var categories = await admin.GetFromJsonAsync<JsonElement[]>(Admin + "/merchant-categories");
        return await Write(admin, Merchants, new
        {
            legalName = second ? "Second Synthetic Merchant" : "Synthetic Merchant",
            displayName = second ? "Second Test Store" : "Test Store",
            merchantType = "Individual", businessChannel = "Physical",
            nationalIdentifier = second ? "0013546791" : "0013546783",
            businessCategoryId = categories![0].GetProperty("id"), representativeName = "Test Representative",
            representativeMobile = "09120000001", contactMobile = "09120000001", province = "Tehran", city = "Tehran",
            postalCode = "1234567890", address = "Synthetic test address"
        });
    }

    private static Task<JsonElement> NewBranch(HttpClient admin, string merchant, string code, bool main = true) =>
        Write(admin, $"{merchant}/branches", new
        {
            branchCode = code, branchName = $"Synthetic Branch {code}", branchType = "Physical",
            province = "Tehran", city = "Tehran", address = "Synthetic branch address", isMainBranch = main
        });

    private static object TerminalInput(Guid branch) => new
    {
        branchId = branch, terminalName = "Synthetic Terminal", terminalType = "PhysicalPOS", allowedOrigins = Array.Empty<string>()
    };

    private static object Commission(int bps = 500, string fixedAmount = "0") => new
    {
        percentageBasisPoints = bps, fixedAmountRial = fixedAmount
    };

    private object MerchantContractInput(Guid account, Guid document, int bps = 500)
    {
        var today = BusinessDate;
        return new
        {
            effectiveFrom = today.AddDays(-1), effectiveTo = today.AddDays(30), signedDocumentId = document,
            commissionPolicy = Commission(bps), settlementPolicy = new
            {
                settlementFrequency = "Daily", minimumSettlementAmountRial = "0", settlementAccountId = account
            }
        };
    }

    [Fact]
    public async Task Merchant_activation_requires_approval_and_suspension_disables_an_active_terminal()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var merchant = await NewMerchant(admin);
        var other = await NewMerchant(admin, second: true);
        Assert.NotEqual(merchant.GetProperty("merchantNumber").GetString(), other.GetProperty("merchantNumber").GetString());

        var path = $"{Merchants}/{merchant.GetProperty("id")}";
        await Problem(await Send(admin, $"{path}/activate", PhaseThreeReason), HttpStatusCode.Conflict);
        var main = await NewBranch(admin, path, "MAIN");
        var branchId = main.GetProperty("id").GetGuid();
        var foreign = await NewBranch(admin, $"{Merchants}/{other.GetProperty("id")}", "MAIN");
        await Problem(await Send(admin, $"{path}/terminals", TerminalInput(foreign.GetProperty("id").GetGuid())), HttpStatusCode.NotFound);
        var terminal = await Write(admin, $"{path}/terminals", TerminalInput(branchId));
        var terminalPath = $"{path}/terminals/{terminal.GetProperty("id")}";
        Assert.Equal(branchId, terminal.GetProperty("branchId").GetGuid());
        await Problem(await Send(admin, $"{terminalPath}/activate", PhaseThreeReason), HttpStatusCode.Conflict);
        await Write(admin, $"{path}/branches/{branchId}/activate", PhaseThreeReason);

        var license = await Write(admin, $"{path}/documents", Upload("BusinessLicense"));
        var signed = await Write(admin, $"{path}/documents", Upload("MerchantAgreement"));
        var representative = await Write(admin, $"{path}/documents", Upload("RepresentativeIdentityDocument"));
        foreach (var document in new[] { license, signed, representative })
            await Write(admin, $"{path}/documents/{document.GetProperty("id")}/approve", PhaseThreeReason);

        var account = await Write(admin, $"{path}/bank-accounts", new
        {
            accountHolderName = "Synthetic Account Holder", bankName = "Synthetic Bank", iban = SyntheticIban
        });
        Assert.Equal("Pending", account.GetProperty("verificationStatus").GetString());
        Assert.DoesNotContain(SyntheticIban, account.ToString());
        var accountPath = $"{path}/bank-accounts/{account.GetProperty("id")}";
        await Problem(await Send(admin, $"{accountPath}/make-primary", PhaseThreeReason), HttpStatusCode.Conflict);
        await Write(admin, $"{accountPath}/approve", PhaseThreeReason);
        await Write(admin, $"{accountPath}/make-primary", PhaseThreeReason);

        await Write(admin, $"{path}/submit", PhaseThreeReason);
        await Write(admin, $"{path}/verify", PhaseThreeReason);
        await Problem(await Send(admin, $"{path}/activate", PhaseThreeReason), HttpStatusCode.Conflict);
        var terms = MerchantContractInput(account.GetProperty("id").GetGuid(), signed.GetProperty("id").GetGuid());
        var contract = await Write(admin, $"{path}/contracts", terms);
        var contractPath = $"{path}/contracts/{contract.GetProperty("id")}";
        await Write(admin, $"{contractPath}/submit", PhaseThreeReason);
        await Write(admin, $"{contractPath}/approve", PhaseThreeReason);
        await Write(admin, $"{contractPath}/activate", PhaseThreeReason);
        var overlap = await Write(admin, $"{path}/contracts", terms);
        var overlapPath = $"{path}/contracts/{overlap.GetProperty("id")}";
        await Write(admin, $"{overlapPath}/submit", PhaseThreeReason);
        await Write(admin, $"{overlapPath}/approve", PhaseThreeReason);
        await Problem(await Send(admin, $"{overlapPath}/activate", PhaseThreeReason), HttpStatusCode.Conflict);
        var newTerms = MerchantContractInput(account.GetProperty("id").GetGuid(), signed.GetProperty("id").GetGuid(), 600);
        await Problem(await Send(admin, contractPath, newTerms, HttpMethod.Put), HttpStatusCode.Conflict);
        var replacement = await Write(admin, $"{contractPath}/replace", newTerms);
        Assert.Equal(2, replacement.GetProperty("contractVersion").GetInt32());
        Assert.Equal(contract.GetProperty("contractNumber").GetString(), replacement.GetProperty("contractNumber").GetString());
        var original = await admin.GetFromJsonAsync<JsonElement>(contractPath);
        Assert.Equal(500, original.GetProperty("commissionPolicy").GetProperty("percentageBasisPoints").GetInt32());
        var active = await Write(admin, $"{path}/activate", PhaseThreeReason);
        Assert.Equal("Active", active.GetProperty("status").GetString());
        await Problem(await Send(admin, $"{path}/branches/{branchId}/suspend", PhaseThreeReason), HttpStatusCode.Conflict);
        Assert.True(Assert.Single((await admin.GetFromJsonAsync<JsonElement[]>($"{path}/branches"))!).GetProperty("isMainBranch").GetBoolean());
        Assert.True((await Write(admin, $"{terminalPath}/activate", PhaseThreeReason)).GetProperty("operational").GetBoolean());

        var correlation = Guid.NewGuid();
        admin.DefaultRequestHeaders.Add("X-Correlation-ID", correlation.ToString());
        var suspended = await Write(admin, $"{path}/suspend", PhaseThreeReason);
        admin.DefaultRequestHeaders.Remove("X-Correlation-ID");
        Assert.Equal("Suspended", suspended.GetProperty("status").GetString());
        var terminalAfter = await admin.GetFromJsonAsync<JsonElement>(terminalPath);
        Assert.Equal("Active", terminalAfter.GetProperty("status").GetString());
        Assert.False(terminalAfter.GetProperty("operational").GetBoolean());
        var events = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/audit-events?correlationId={correlation}");
        Assert.Contains(events.GetProperty("items").EnumerateArray(), entry =>
            entry.GetProperty("targetId").GetGuid() == merchant.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Commission_preview_uses_exact_rial_and_rejects_negative_merchant_net()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var path = $"{Merchants}/commission-preview";
        var preview = await Write(admin, path, new { amountRial = "40000000", commissionPolicy = Commission() });
        Assert.Equal("IRR", preview.GetProperty("currency").GetString());
        Assert.Equal("2000000", preview.GetProperty("commissionRial").GetString());
        Assert.Equal("38000000", preview.GetProperty("merchantNetRial").GetString());
        await Problem(await Send(admin, path, new { amountRial = "1", commissionPolicy = Commission(0, "2") }), HttpStatusCode.BadRequest);
    }

    private static Task<JsonElement> MerchantUser(HttpClient admin, string merchant, string username, string password,
        string role, Guid? branchId = null) => Write(admin, $"{merchant}/users", new
        {
            username, displayName = username, password, role, branchId, reason = "Synthetic user provisioning"
        });

    [Fact]
    public async Task Merchant_branch_scope_documents_and_sessions_are_isolated_by_current_membership()
    {
        using var browser = Browser(AdminOrigin);
        await SuperAdmin(browser);
        var first = await NewMerchant(browser);
        var second = await NewMerchant(browser, second: true);
        var firstId = first.GetProperty("id").GetGuid();
        var secondId = second.GetProperty("id").GetGuid();
        var firstPath = $"{Merchants}/{firstId}";
        var secondPath = $"{Merchants}/{secondId}";
        var ownBranch = (await NewBranch(browser, firstPath, "MAIN")).GetProperty("id").GetGuid();
        var otherBranch = (await NewBranch(browser, firstPath, "OTHER", main: false)).GetProperty("id").GetGuid();
        var ownDoc = (await Write(browser, $"{firstPath}/documents", Upload("BusinessLicense"))).GetProperty("id").GetGuid();
        var foreignDoc = (await Write(browser, $"{secondPath}/documents", Upload("BusinessLicense"))).GetProperty("id").GetGuid();
        var password = Password();
        var member = await MerchantUser(browser, firstPath, "branch-manager", password, "BranchManager", ownBranch);

        SetOrigin(browser, CustomerOrigin);
        await Login(browser);
        await Problem(await browser.GetAsync($"{Portal}/memberships"), HttpStatusCode.Forbidden, "ORIGIN_DENIED");
        SetOrigin(browser, MerchantOrigin);
        await Problem(await browser.GetAsync($"{Portal}/memberships"), HttpStatusCode.Unauthorized);
        var initial = await Write(browser, $"{MerchantAuth}/login", new { username = "branch-manager", password });
        Assert.True(initial.GetProperty("mustChangePassword").GetBoolean());
        await Problem(await browser.GetAsync($"{Portal}/branches"), HttpStatusCode.Forbidden);
        var me = await Write(browser, $"{MerchantAuth}/change-password", new { currentPassword = password, newPassword = Password() });
        Assert.False(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.NotEqual(initial.GetProperty("sessionId").GetGuid(), me.GetProperty("sessionId").GetGuid());

        var memberships = await browser.GetFromJsonAsync<JsonElement[]>($"{Portal}/memberships");
        Assert.Equal(firstId, Assert.Single(memberships!).GetProperty("merchantId").GetGuid());
        var branches = await browser.GetFromJsonAsync<JsonElement[]>($"{Portal}/branches?merchantId={firstId}");
        Assert.Equal(ownBranch, Assert.Single(branches!).GetProperty("id").GetGuid());
        await Problem(await browser.GetAsync($"{Portal}/branches/{otherBranch}?merchantId={firstId}"), HttpStatusCode.NotFound);
        await Problem(await browser.GetAsync($"{Portal}/me?merchantId={secondId}"), HttpStatusCode.NotFound);
        using var anonymous = Browser(MerchantOrigin);
        await Problem(await anonymous.GetAsync($"{Portal}/documents/{foreignDoc}?merchantId={secondId}"), HttpStatusCode.Unauthorized);
        using var merchantOnly = Browser(MerchantOrigin);
        var password2 = Password();
        SetOrigin(browser, AdminOrigin);
        var owner = await MerchantUser(browser, firstPath, "merchant-owner", password2, "MerchantOwner");
        await Problem(await Send(browser, $"{firstPath}/users/{owner.GetProperty("id")}/suspend", PhaseThreeReason), HttpStatusCode.Conflict);
        await Write(merchantOnly, $"{MerchantAuth}/login", new { username = "merchant-owner", password = password2 });
        await Write(merchantOnly, $"{MerchantAuth}/change-password", new { currentPassword = password2, newPassword = Password() });
        using var image = await merchantOnly.GetAsync($"{Portal}/documents/{ownDoc}?merchantId={firstId}");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.True(image.Headers.CacheControl?.NoStore);
        Assert.Equal(Image, await image.Content.ReadAsByteArrayAsync());
        await Problem(await merchantOnly.GetAsync($"{Portal}/documents/{foreignDoc}?merchantId={firstId}"), HttpStatusCode.NotFound);
        SetOrigin(merchantOnly, AdminOrigin);
        await Problem(await merchantOnly.GetAsync(Merchants), HttpStatusCode.Unauthorized);

        await Write(browser, $"{firstPath}/users/{member.GetProperty("id")}/suspend", PhaseThreeReason);
        SetOrigin(browser, MerchantOrigin);
        await Problem(await browser.GetAsync($"{Portal}/branches?merchantId={firstId}"), HttpStatusCode.NotFound);
        SetOrigin(browser, CustomerOrigin);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(Me)).StatusCode);
        SetOrigin(browser, AdminOrigin);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(Merchants)).StatusCode);
    }

    private static void SetOrigin(HttpClient browser, string origin)
    {
        browser.DefaultRequestHeaders.Remove("Origin");
        browser.DefaultRequestHeaders.Add("Origin", origin);
    }
}
