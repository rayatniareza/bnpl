using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string CustomerSupport = Me + "/support";
    private const string Conversations = CustomerSupport + "/conversations";

    private static async Task<HttpResponseMessage> CustomerSupportSend(HttpClient client, string path, object body, string? key)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>($"{Auth}/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> CustomerSupportWrite(HttpClient client, string path, object body)
    {
        using var response = await CustomerSupportSend(client, path, body, Guid.NewGuid().ToString("D"));
        Assert.True(response.IsSuccessStatusCode, $"POST {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Customer_support_requires_authenticated_eligible_customer_and_valid_operation_key()
    {
        using var anonymous = Browser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Conversations)).StatusCode);
        using var unverified = Browser();
        await Login(unverified);
        using var denied = await CustomerSupportSend(unverified, Conversations, new { body = "Synthetic request" }, Guid.NewGuid().ToString("D"));
        Assert.False(denied.IsSuccessStatusCode);

        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        using var owner = Browser();
        await ApprovedTicketCustomer(owner, admin);
        using var missing = await CustomerSupportSend(owner, Conversations, new { body = "Missing key" }, null);
        using var invalid = await CustomerSupportSend(owner, Conversations, new { body = "Invalid key" }, "not-a-uuid");
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var list = await owner.GetFromJsonAsync<JsonElement>(Conversations);
        Assert.Empty(list.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Customer_support_create_and_reply_are_idempotent_scoped_and_public_only()
    {
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        using var owner = Browser();
        var customer = await ApprovedTicketCustomer(owner, admin);
        AllowCrm(actor, customer);
        var categories = await owner.GetFromJsonAsync<JsonElement>($"{CustomerSupport}/categories");
        Assert.NotEmpty(categories.EnumerateArray());
        Assert.All(categories.EnumerateArray(), category =>
        {
            Assert.False(string.IsNullOrWhiteSpace(category.GetProperty("code").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(category.GetProperty("label").GetString()));
        });

        var key = Guid.NewGuid().ToString("D");
        var initial = new { body = "Customer initial marker" };
        using var first = await CustomerSupportSend(owner, Conversations, initial, key);
        Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync());
        var created = await first.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        Assert.False(string.IsNullOrWhiteSpace(created.GetProperty("reference").GetString()));
        Assert.True(created.GetProperty("canReply").GetBoolean());
        using var replay = await CustomerSupportSend(owner, Conversations, initial, key);
        Assert.True(replay.IsSuccessStatusCode);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        using var changed = await CustomerSupportSend(owner, Conversations, new { body = "Changed request" }, key);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);

        var path = $"{Conversations}/{id:D}";
        var adminPath = $"{Tickets}/{id:D}";
        var adminDetail = await admin.GetFromJsonAsync<JsonElement>(adminPath);
        Assert.Equal("other", adminDetail.GetProperty("categoryCode").GetString());
        var version = adminDetail.GetProperty("version").GetInt32();
        var reply = await TicketWrite(admin, $"{adminPath}/messages", new { body = "Support public marker", version });
        var publicDetail = await owner.GetFromJsonAsync<JsonElement>(path);
        var publicTime = publicDetail.GetProperty("updatedAt").GetString();
        await TicketWrite(admin, $"{adminPath}/internal-notes", new { body = "Secret internal marker", version = reply.GetProperty("version").GetInt32() });
        var afterNote = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(publicTime, afterNote.GetProperty("updatedAt").GetString());
        Assert.DoesNotContain("Secret internal marker", afterNote.ToString());

        var replyKey = Guid.NewGuid().ToString("D");
        var customerReply = new { body = "Customer follow-up marker" };
        using var sent = await CustomerSupportSend(owner, $"{path}/messages", customerReply, replyKey);
        Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync());
        var sentId = (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var repeated = await CustomerSupportSend(owner, $"{path}/messages", customerReply, replyKey);
        Assert.True(repeated.IsSuccessStatusCode);
        Assert.Equal(sentId, (await repeated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        using var conflicting = await CustomerSupportSend(owner, $"{path}/messages", new { body = "Different follow-up" }, replyKey);
        Assert.Equal(HttpStatusCode.Conflict, conflicting.StatusCode);
        var messages = await owner.GetFromJsonAsync<JsonElement>($"{path}/messages");
        var items = messages.GetProperty("items").EnumerateArray().ToArray();
        Assert.Single(items, message => message.GetProperty("body").GetString() == "Customer follow-up marker");
        Assert.Contains(items, message => message.GetProperty("sender").GetString() == "Support" && message.GetProperty("body").GetString() == "Support public marker");
        Assert.DoesNotContain("Secret internal marker", messages.ToString());
        Assert.DoesNotContain("Different follow-up", messages.ToString());
        Assert.Contains("Customer follow-up marker", await admin.GetStringAsync($"{adminPath}/messages"));

        using var other = Browser();
        await Login(other, "09120000002");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{path}/messages")).StatusCode);
        using var foreignReply = await CustomerSupportSend(other, $"{path}/messages", new { body = "Foreign" }, Guid.NewGuid().ToString("D"));
        Assert.False(foreignReply.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Customer_support_concurrent_same_key_creates_at_most_one_conversation_and_message()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        using var owner = Browser();
        await ApprovedTicketCustomer(owner, admin);
        var key = Guid.NewGuid().ToString("D");
        var requests = await Task.WhenAll(
            CustomerSupportSend(owner, Conversations, new { body = "Concurrent create marker" }, key),
            CustomerSupportSend(owner, Conversations, new { body = "Concurrent create marker" }, key));
        try
        {
            Assert.Contains(requests, response => response.IsSuccessStatusCode);
        }
        finally { foreach (var response in requests) response.Dispose(); }
        var list = await owner.GetFromJsonAsync<JsonElement>(Conversations);
        var conversation = Assert.Single(list.GetProperty("items").EnumerateArray());
        var path = $"{Conversations}/{conversation.GetProperty("id").GetGuid():D}/messages";
        var replyKey = Guid.NewGuid().ToString("D");
        var replies = await Task.WhenAll(
            CustomerSupportSend(owner, path, new { body = "Concurrent reply marker" }, replyKey),
            CustomerSupportSend(owner, path, new { body = "Concurrent reply marker" }, replyKey));
        try
        {
            Assert.Contains(replies, response => response.IsSuccessStatusCode);
        }
        finally { foreach (var response in replies) response.Dispose(); }
        using var replay = await CustomerSupportSend(owner, path, new { body = "Concurrent reply marker" }, replyKey);
        Assert.True(replay.IsSuccessStatusCode);
        var messages = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Single(messages.GetProperty("items").EnumerateArray(), item => item.GetProperty("body").GetString() == "Concurrent reply marker");
        using var noKey = await CustomerSupportSend(owner, path, new { body = "Missing reply key" }, null);
        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
    }

    [Fact]
    public async Task Customer_support_pagination_and_closed_conversations_preserve_history()
    {
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        using var owner = Browser();
        var customer = await ApprovedTicketCustomer(owner, admin);
        AllowCrm(actor, customer);
        var created = await CustomerSupportWrite(owner, Conversations, new { body = "First marker" });
        var id = created.GetProperty("id").GetGuid();
        var path = $"{Conversations}/{id:D}";
        await CustomerSupportWrite(owner, $"{path}/messages", new { body = "Second marker" });
        await CustomerSupportWrite(owner, $"{path}/messages", new { body = "Third marker" });
        await CustomerSupportWrite(owner, Conversations, new { body = "Another conversation" });
        var list = await owner.GetFromJsonAsync<JsonElement>($"{Conversations}?page=1&pageSize=1");
        Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.True(list.GetProperty("hasMore").GetBoolean());
        var latest = await owner.GetFromJsonAsync<JsonElement>($"{path}/messages?pageSize=2");
        Assert.True(latest.GetProperty("hasMore").GetBoolean());
        var latestItems = latest.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Second marker", "Third marker" }, latestItems.Select(item => item.GetProperty("body").GetString()).ToArray());
        var cursor = Uri.EscapeDataString(latest.GetProperty("nextCursor").GetString()!);
        var older = await owner.GetFromJsonAsync<JsonElement>($"{path}/messages?pageSize=2&before={cursor}");
        Assert.Equal("First marker", Assert.Single(older.GetProperty("items").EnumerateArray()).GetProperty("body").GetString());
        Assert.False(older.GetProperty("hasMore").GetBoolean());

        var adminPath = $"{Tickets}/{id:D}";
        var detail = await admin.GetFromJsonAsync<JsonElement>(adminPath);
        var version = detail.GetProperty("version").GetInt32();
        var triage = await TicketWrite(admin, $"{adminPath}/transitions", new { action = "triage", version });
        var claim = await TicketWrite(admin, $"{adminPath}/assignment", new { operation = "claim", version = triage.GetProperty("version").GetInt32() });
        var start = await TicketWrite(admin, $"{adminPath}/transitions", new { action = "start", version = claim.GetProperty("version").GetInt32() });
        var resolve = await TicketWrite(admin, $"{adminPath}/transitions", new { action = "resolve", body = "Resolved marker", resolutionCode = "done", version = start.GetProperty("version").GetInt32() });
        await TicketWrite(admin, $"{adminPath}/transitions", new { action = "close", reason = "Synthetic closure", version = resolve.GetProperty("version").GetInt32() });
        var closed = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("ended", closed.GetProperty("status").GetString());
        Assert.False(closed.GetProperty("canReply").GetBoolean());
        using var denied = await CustomerSupportSend(owner, $"{path}/messages", new { body = "After closure" }, Guid.NewGuid().ToString("D"));
        Assert.False(denied.IsSuccessStatusCode);
        var history = await owner.GetStringAsync($"{path}/messages");
        Assert.Contains("Resolved marker", history);
        Assert.DoesNotContain("After closure", history);
    }
}
