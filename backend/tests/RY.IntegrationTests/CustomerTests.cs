using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string Kyc = Me + "/kyc";
    private const string Applications = Admin + "/kyc/applications";
    private static readonly object Profile = new
    {
        firstName = "نام", lastName = "آزمایشی", nationalId = "0013546783", birthDateJalali = "۱۳۷۰/۰۱/۰۱"
    };
    private static readonly byte[] Image = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private static MultipartFormDataContent Upload(string type = "NationalCardFront", byte[]? bytes = null,
        string fileName = "synthetic.png", string mediaType = "image/png")
    {
        var image = new ByteArrayContent(bytes ?? Image);
        image.Headers.ContentType = new(mediaType);
        return new MultipartFormDataContent { { new StringContent(type), "documentType" }, { image, "file", fileName } };
    }

    private async Task<JsonElement> Submit(HttpClient owner)
    {
        await Login(owner);
        await Write(owner, $"{Me}/profile", Profile, HttpMethod.Put);
        var profile = await owner.GetFromJsonAsync<JsonElement>(Me);
        Assert.Equal("نام", profile.GetProperty("firstName").GetString());
        Assert.Equal("1991-03-21", profile.GetProperty("birthDate").GetString());
        Assert.Equal("*******783", profile.GetProperty("nationalId").GetString());
        var draft = await Write(owner, Kyc);
        Assert.Equal("Draft", draft.GetProperty("status").GetString());
        await Write(owner, $"{Kyc}/draft", Profile, HttpMethod.Put);
        foreach (var side in new[] { "NationalCardFront", "NationalCardBack" })
            await Write(owner, $"{Me}/documents", Upload(side));
        var submitted = await Write(owner, $"{Kyc}/submit");
        Assert.Equal("Submitted", submitted.GetProperty("status").GetString());
        Assert.Equal(profile.GetProperty("id").GetGuid(), submitted.GetProperty("customerId").GetGuid());
        Assert.Equal(2, submitted.GetProperty("documents").GetArrayLength());
        return submitted;
    }

    [Fact]
    public async Task Private_images_persist_and_only_the_owner_can_read_them()
    {
        using var owner = Browser();
        var application = await Submit(owner);
        var document = application.GetProperty("documents")[0].GetProperty("id").GetGuid();
        var path = $"{Me}/documents/{document}";
        using var other = Browser();
        await Problem(await other.GetAsync(path), HttpStatusCode.Unauthorized);
        await Login(other, "09120000002");
        await Problem(await other.GetAsync(path), HttpStatusCode.NotFound);
        var otherProfile = await other.GetFromJsonAsync<JsonElement>($"{Me}?customerId={application.GetProperty("customerId")}");
        Assert.NotEqual(application.GetProperty("customerId").GetGuid(), otherProfile.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, otherProfile.GetProperty("firstName").ValueKind);
        Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>($"{Me}/documents"))!);
        using var image = await owner.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.True(image.Headers.CacheControl?.NoStore);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Image, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Unsupported_forged_and_oversize_uploads_do_not_create_documents()
    {
        using var owner = Browser();
        await Login(owner);
        await Write(owner, $"{Me}/profile", Profile, HttpMethod.Put);
        await Write(owner, Kyc);
        var path = $"{Me}/documents";
        await Problem(await Send(owner, path, Upload(fileName: "file.pdf", mediaType: "application/pdf")),
            HttpStatusCode.BadRequest, "document.unsupported_type");
        await Problem(await Send(owner, path, Upload(bytes: [1, 2, 3])), HttpStatusCode.BadRequest, "document.invalid_image");
        await Problem(await Send(owner, path, Upload(bytes: new byte[1_048_577])), HttpStatusCode.BadRequest, "document.too_large");
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement[]>(path))!);
    }

    [Fact]
    public async Task Support_can_read_customers_but_not_approve_kyc_or_elevate_permissions()
    {
        using var owner = Browser();
        var application = await Submit(owner);
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var password = Password();
        var user = await Write(admin, $"{Admin}/users", new
        {
            username = "support", displayName = "Test Support", password, roles = new[] { "CustomerSupport" }
        });
        using var support = Browser(AdminOrigin);
        var me = await StaffLogin(support, "support", password);
        var permissions = me.GetProperty("permissions").Deserialize<string[]>()!;
        Assert.Contains("customers.read", permissions);
        Assert.DoesNotContain("customers.kyc.approve", permissions);
        var id = application.GetProperty("customerId").GetGuid();
        var customer = await support.GetFromJsonAsync<JsonElement>($"{Admin}/customers/{id}");
        Assert.Equal(id, customer.GetProperty("id").GetGuid());
        Assert.DoesNotContain("0013546783", customer.ToString());
        await Problem(await Send(support, $"{Applications}/{application.GetProperty("id")}/approve", new { reason = "approval" }),
            HttpStatusCode.Forbidden);
        var path = $"{Admin}/users/{user.GetProperty("id")}";
        var version = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("version");
        await Problem(await Send(support, $"{path}/roles", new { roles = new[] { "SuperAdmin" }, version }, HttpMethod.Put),
            HttpStatusCode.Forbidden);
        await Problem(await Send(support, $"{Admin}/roles", new { name = "Elevated", permissions = new[] { "identity.roles.update" } }),
            HttpStatusCode.Forbidden);
        await Problem(await support.GetAsync($"{Admin}/audit-events"), HttpStatusCode.Forbidden);
        Assert.Equal("Submitted", (await owner.GetFromJsonAsync<JsonElement>(Kyc)).GetProperty("status").GetString());
        var unchanged = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("CustomerSupport", Assert.Single(unchanged.GetProperty("roles").Deserialize<string[]>()!));
    }

    [Fact]
    public async Task Approve_documents_then_application_and_check_audit_and_suspension()
    {
        using var owner = Browser();
        var application = await Submit(owner);
        using var admin = Browser(AdminOrigin);
        var reviewer = await SuperAdmin(admin);
        var path = $"{Applications}/{application.GetProperty("id")}";
        var assigned = await Write(admin, $"{path}/assign");
        Assert.Equal("UnderReview", assigned.GetProperty("status").GetString());
        await Problem(await Send(admin, $"{path}/approve", new { reason = "Checked" }), HttpStatusCode.Conflict);
        foreach (var document in application.GetProperty("documents").EnumerateArray())
        {
            var file = $"{Admin}/documents/{document.GetProperty("id")}";
            Assert.Equal(Image, await admin.GetByteArrayAsync(file));
            var approved = await Write(admin, $"{file}/approve", new { reason = "Checked" });
            Assert.Equal("Approved", approved.GetProperty("reviewStatus").GetString());
        }
        await Write(admin, $"{path}/approve", new { reason = "Checked" });
        var profile = await owner.GetFromJsonAsync<JsonElement>(Me);
        Assert.Equal("Active", profile.GetProperty("status").GetString());
        Assert.Equal("Approved", profile.GetProperty("kycStatus").GetString());
        var customer = $"{Admin}/customers/{profile.GetProperty("id")}";
        var correlation = Guid.NewGuid();
        admin.DefaultRequestHeaders.Add("X-Correlation-ID", correlation.ToString());
        var suspended = await Write(admin, $"{customer}/suspend", new { reason = "Synthetic private reason" });
        admin.DefaultRequestHeaders.Remove("X-Correlation-ID");
        Assert.Equal("Suspended", suspended.GetProperty("status").GetString());
        await Problem(await owner.GetAsync(Me), HttpStatusCode.Unauthorized);
        var events = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/audit-events?correlationId={correlation}");
        var entry = Assert.Single(events.GetProperty("items").EnumerateArray(), e =>
            e.GetProperty("targetId").GetGuid() == profile.GetProperty("id").GetGuid());
        Assert.Equal(reviewer.GetProperty("id").GetGuid(), entry.GetProperty("actorId").GetGuid());
        Assert.Equal(correlation, entry.GetProperty("correlationId").GetGuid());
        var detail = await admin.GetStringAsync($"{Admin}/audit-events/{entry.GetProperty("id")}");
        Assert.DoesNotContain("Synthetic private reason", detail);
        Assert.DoesNotContain("0013546783", detail);
        var restored = await Write(admin, $"{customer}/activate", new { reason = "Synthetic activation" });
        Assert.Equal("Active", restored.GetProperty("status").GetString());
        await Problem(await owner.GetAsync(Me), HttpStatusCode.Unauthorized);
        clock.Advance(61);
        await Login(owner);
        Assert.Equal(profile.GetProperty("id").GetGuid(), (await owner.GetFromJsonAsync<JsonElement>(Me)).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Correction_preserves_original_snapshot_and_document_then_allows_resubmission_and_rejection()
    {
        using var owner = Browser();
        var original = await Submit(owner);
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var path = $"{Applications}/{original.GetProperty("id")}";
        await Write(admin, $"{path}/assign");
        var front = original.GetProperty("documents").EnumerateArray().Single(d => d.GetProperty("documentType").GetString() == "NationalCardFront");
        var decision = new { reason = "Please replace the front image", internalReviewNotes = "Restricted notes" };
        await Write(admin, $"{Admin}/documents/{front.GetProperty("id")}/request-replacement", new { decision.reason });
        await Write(admin, $"{path}/request-changes", decision);
        var requested = await owner.GetFromJsonAsync<JsonElement>(Kyc);
        Assert.Equal("ChangesRequested", requested.GetProperty("status").GetString());
        Assert.Equal(decision.reason, requested.GetProperty("customerVisibleMessage").GetString());
        Assert.DoesNotContain(decision.internalReviewNotes, requested.ToString());
        await Write(owner, Kyc);
        var replacement = await Write(owner, $"{Me}/documents", Upload());
        Assert.Equal(2, replacement.GetProperty("version").GetInt32());
        Assert.NotEqual(front.GetProperty("id").GetGuid(), replacement.GetProperty("id").GetGuid());
        var revised = await Write(owner, $"{Kyc}/submit");
        Assert.Equal(2, revised.GetProperty("applicationVersion").GetInt32());
        var next = $"{Applications}/{revised.GetProperty("id")}";
        await Write(admin, $"{next}/assign");
        await Write(admin, $"{next}/reject", decision);
        var history = await owner.GetFromJsonAsync<JsonElement>($"{Kyc}/history");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal("Rejected", history[0].GetProperty("status").GetString());
        Assert.Equal("ChangesRequested", history[1].GetProperty("status").GetString());
        Assert.Contains(history[1].GetProperty("documents").EnumerateArray(), d => d.GetProperty("id").GetGuid() == front.GetProperty("id").GetGuid());
        Assert.DoesNotContain(decision.internalReviewNotes, history.ToString());
    }

    [Fact]
    public async Task Competing_decisions_have_exactly_one_durable_winner()
    {
        using var owner = Browser();
        var application = await Submit(owner);
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var path = $"{Applications}/{application.GetProperty("id")}";
        var review = await Write(admin, $"{path}/assign");
        var decision = new { reason = "Synthetic review", version = review.GetProperty("version") };
        var results = await Task.WhenAll(Send(admin, $"{path}/reject", decision), Send(admin, $"{path}/request-changes", decision));
        var winner = Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        await Problem(Assert.Single(results, r => r != winner), HttpStatusCode.Conflict);
        var persisted = await owner.GetFromJsonAsync<JsonElement>(Kyc);
        Assert.Equal(winner == results[0] ? "Rejected" : "ChangesRequested", persisted.GetProperty("status").GetString());
    }
}
