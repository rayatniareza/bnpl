using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string FollowUps = Kyc + "/follow-ups";

    [Fact]
    public async Task Kyc_follow_up_migration_preserves_preexisting_submitted_application()
    {
        // WorkflowTests initializes a unique disposable scenario database for each test.
        async Task MigrateCustomers(string? target = null)
        {
            var contextType = typeof(RY.Customers.CustomersModule).Assembly.GetTypes()
                .Single(t => t.IsSubclassOf(typeof(DbContext)));
            await using var scope = api.Services.CreateAsyncScope();
            var context = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
            await context.Database.MigrateAsync(target);
        }

        await MigrateCustomers("20261219204627_Onboarding");
        using var owner = Browser();
        var application = await Submit(owner);
        var applicationId = application.GetProperty("id").GetGuid();
        var version = application.GetProperty("version").GetInt32();

        await MigrateCustomers();
        var preserved = await owner.GetFromJsonAsync<JsonElement>(Kyc);
        Assert.Equal(applicationId, preserved.GetProperty("id").GetGuid());
        Assert.Equal(version, preserved.GetProperty("version").GetInt32());
        Assert.Equal("Submitted", preserved.GetProperty("status").GetString());
        Assert.Equal(2, preserved.GetProperty("documents").GetArrayLength());
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement[]>(FollowUps))!);
        using var created = await Send(owner, FollowUps, new { applicationId, version });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    [Fact]
    public async Task Kyc_follow_up_concurrent_requests_have_one_durable_audited_winner()
    {
        using var owner = Browser();
        var application = await Submit(owner);
        var applicationId = application.GetProperty("id").GetGuid();
        var version = application.GetProperty("version").GetInt32();
        var body = new { applicationId, version };

        using var other = Browser();
        await Problem(await other.GetAsync(FollowUps), HttpStatusCode.Unauthorized);
        await Login(other, "09120000002");
        await Problem(await Send(other, FollowUps, body), HttpStatusCode.NotFound, "customer.not_found");
        Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>(FollowUps))!);

        using var gateway = Browser("http://localhost:5175");
        await Problem(await gateway.GetAsync(FollowUps), HttpStatusCode.Forbidden, "ORIGIN_DENIED");
        await Problem(await owner.PostAsJsonAsync(FollowUps, body), HttpStatusCode.BadRequest, "CSRF_INVALID");
        await Problem(await Send(owner, FollowUps, new { applicationId, version, note = "not allowed" }), HttpStatusCode.BadRequest);
        await Problem(await Send(owner, FollowUps, new { applicationId, version = version + 1 }),
            HttpStatusCode.Conflict, "customer.conflict");

        var correlation = Guid.NewGuid();
        owner.DefaultRequestHeaders.Add("X-Correlation-ID", correlation.ToString());
        var results = await Task.WhenAll(Send(owner, FollowUps, body), Send(owner, FollowUps, body));
        using var created = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        using var duplicate = Assert.Single(results, r => r != created);
        await Problem(duplicate, HttpStatusCode.Conflict, "kyc.follow_up_open");
        var record = await created.Content.ReadFromJsonAsync<JsonElement>();
        var reference = record.GetProperty("trackingReference").GetGuid();
        Assert.NotEqual(Guid.Empty, reference);
        Assert.Equal(applicationId, record.GetProperty("applicationId").GetGuid());
        Assert.Equal(version, record.GetProperty("version").GetInt32());
        Assert.Equal("Open", record.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, record.GetProperty("resolvedAt").ValueKind);
        Assert.Equal(6, record.EnumerateObject().Count());

        using var refreshed = Browser();
        clock.Advance(61);
        await Login(refreshed);
        var persisted = Assert.Single((await refreshed.GetFromJsonAsync<JsonElement[]>(FollowUps))!);
        Assert.Equal(reference, persisted.GetProperty("trackingReference").GetGuid());
        Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>(FollowUps))!);

        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var audit = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/audit-events?correlationId={correlation}");
        var entry = Assert.Single(audit.GetProperty("items").EnumerateArray());
        Assert.Equal(reference, entry.GetProperty("targetId").GetGuid());
        Assert.DoesNotContain("not allowed", entry.ToString());

        // Exercise the partial-unique constraint independently of the application's advisory lock.
        await using var insert = api.Services.GetRequiredService<NpgsqlDataSource>().CreateCommand("""
            INSERT INTO customers.kyc_follow_ups (tracking_reference, application_id, customer_id, version, created_at)
            SELECT @reference, application_id, customer_id, version + 1, now()
            FROM customers.kyc_follow_ups WHERE tracking_reference = @original
            """);
        insert.Parameters.AddWithValue("reference", Guid.NewGuid());
        insert.Parameters.AddWithValue("original", reference);
        var violated = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, violated.SqlState);
        Assert.Equal("IX_kyc_follow_ups_application_id_customer_id", violated.ConstraintName);
    }

    [Fact]
    public async Task Kyc_follow_up_existing_permissions_and_case_scope_control_durable_resolution()
    {
        using var owner = Browser();
        var application = await Submit(owner);
        var applicationId = application.GetProperty("id").GetGuid();
        var body = new { applicationId, version = application.GetProperty("version").GetInt32() };
        var created = await Write(owner, FollowUps, body);
        var reference = created.GetProperty("trackingReference").GetGuid();
        var casePath = $"{Applications}/{applicationId}";
        var adminPath = $"{casePath}/follow-ups";
        var resolve = $"{adminPath}/{reference}/resolve";

        using var admin = Browser(AdminOrigin);
        var reviewer = await SuperAdmin(admin);
        var review = await Write(admin, $"{casePath}/assign");
        var updatedBody = new { applicationId, version = review.GetProperty("version").GetInt32() };
        await Problem(await Send(owner, FollowUps, body), HttpStatusCode.Conflict, "customer.conflict");
        await Problem(await Send(owner, FollowUps, updatedBody), HttpStatusCode.Conflict, "kyc.follow_up_open");

        var password = Password();
        await Write(admin, $"{Admin}/users", new
        {
            username = "support", displayName = "Test Support", password, roles = new[] { "CustomerSupport" }
        });
        using var support = Browser(AdminOrigin);
        await StaffLogin(support, "support", password);
        var queue = await support.GetFromJsonAsync<JsonElement>(Applications);
        Assert.True(Assert.Single(queue.GetProperty("items").EnumerateArray()).GetProperty("hasOpenFollowUp").GetBoolean());
        var visible = Assert.Single((await support.GetFromJsonAsync<JsonElement[]>(adminPath))!);
        Assert.Equal(reference, visible.GetProperty("trackingReference").GetGuid());
        Assert.Equal(6, visible.EnumerateObject().Count());
        await Problem(await Send(support, resolve), HttpStatusCode.Forbidden);
        var otherPassword = Password();
        await Write(admin, $"{Admin}/users", new
        {
            username = "otherreviewer", displayName = "Other Reviewer", password = otherPassword, roles = new[] { "KycReviewer" }
        });
        using var otherReviewer = Browser(AdminOrigin);
        await StaffLogin(otherReviewer, "otherreviewer", otherPassword);
        Assert.Single((await otherReviewer.GetFromJsonAsync<JsonElement[]>(adminPath))!);
        await Problem(await Send(otherReviewer, resolve), HttpStatusCode.Forbidden, "customer.forbidden");
        await Problem(await Send(owner, resolve), HttpStatusCode.Forbidden, "ORIGIN_DENIED");
        await Problem(await Send(admin, $"{Applications}/{Guid.NewGuid()}/follow-ups/{reference}/resolve"), HttpStatusCode.NotFound);
        await Problem(await Send(admin, $"{adminPath}/{Guid.NewGuid()}/resolve"), HttpStatusCode.NotFound);

        var correlation = Guid.NewGuid();
        admin.DefaultRequestHeaders.Add("X-Correlation-ID", correlation.ToString());
        var outcomes = await Task.WhenAll(Send(admin, resolve), Send(admin, resolve));
        using var winner = Assert.Single(outcomes, r => r.StatusCode == HttpStatusCode.OK);
        using var loser = Assert.Single(outcomes, r => r != winner);
        await Problem(loser, HttpStatusCode.Conflict, "customer.conflict");
        var resolved = Assert.Single((await owner.GetFromJsonAsync<JsonElement[]>(FollowUps))!);
        Assert.Equal(reference, resolved.GetProperty("trackingReference").GetGuid());
        Assert.Equal("Resolved", resolved.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, resolved.GetProperty("resolvedAt").ValueKind);
        var unchanged = await owner.GetFromJsonAsync<JsonElement>(Kyc);
        Assert.Equal("UnderReview", unchanged.GetProperty("status").GetString());
        Assert.Equal(updatedBody.version, unchanged.GetProperty("version").GetInt32());

        queue = await support.GetFromJsonAsync<JsonElement>(Applications);
        Assert.False(Assert.Single(queue.GetProperty("items").EnumerateArray()).GetProperty("hasOpenFollowUp").GetBoolean());
        var audit = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/audit-events?correlationId={correlation}");
        var entry = Assert.Single(audit.GetProperty("items").EnumerateArray());
        Assert.Equal(reference, entry.GetProperty("targetId").GetGuid());
        Assert.Equal(reviewer.GetProperty("id").GetGuid(), entry.GetProperty("actorId").GetGuid());
        var next = await Write(owner, FollowUps, updatedBody);
        Assert.NotEqual(reference, next.GetProperty("trackingReference").GetGuid());
        Assert.Equal("Open", next.GetProperty("status").GetString());

        await Write(admin, $"{casePath}/request-changes", new { reason = "Synthetic correction" });
        var correction = await owner.GetFromJsonAsync<JsonElement>(Kyc);
        await Problem(await Send(owner, FollowUps, new { applicationId, version = correction.GetProperty("version") }),
            HttpStatusCode.Conflict, "customer.conflict");
        queue = await support.GetFromJsonAsync<JsonElement>($"{Applications}?status=ChangesRequested");
        Assert.True(Assert.Single(queue.GetProperty("items").EnumerateArray()).GetProperty("hasOpenFollowUp").GetBoolean());
        var draft = await Write(owner, Kyc);
        var draftId = draft.GetProperty("id").GetGuid();
        Assert.Equal(2, (await owner.GetFromJsonAsync<JsonElement[]>(FollowUps))!.Length);
        await Problem(await Send(owner, FollowUps, new { applicationId = draftId, version = draft.GetProperty("version") }),
            HttpStatusCode.Conflict, "customer.conflict");
        await Problem(await support.GetAsync($"{Applications}/{draftId}/follow-ups"), HttpStatusCode.NotFound);
        var submitted = await Write(owner, $"{Kyc}/submit");
        var newCase = await Write(owner, FollowUps, new { applicationId = draftId, version = submitted.GetProperty("version") });
        var previousReference = next.GetProperty("trackingReference").GetGuid();
        await Problem(await Send(admin, $"{Applications}/{draftId}/follow-ups/{previousReference}/resolve"), HttpStatusCode.NotFound);
        var historical = await Write(admin, $"{adminPath}/{previousReference}/resolve");
        Assert.Equal("Resolved", historical.GetProperty("status").GetString());
        var history = (await owner.GetFromJsonAsync<JsonElement[]>(FollowUps))!;
        Assert.Equal(3, history.Length);
        Assert.Equal(newCase.GetProperty("trackingReference").GetGuid(), history[0].GetProperty("trackingReference").GetGuid());
    }
}
