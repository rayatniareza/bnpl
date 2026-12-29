using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string Tickets = Crm + "/tickets";
    private const string TicketCategories = Crm + "/categories";

    private static async Task<HttpResponseMessage> TicketSend(HttpClient client, string path, object body,
        Guid key, HttpMethod? method = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>($"{Staff}/csrf");
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> TicketWrite(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        using var response = await TicketSend(client, path, body, Guid.NewGuid(), method);
        Assert.True(response.IsSuccessStatusCode, $"{method ?? HttpMethod.Post} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<Guid> ApprovedTicketCustomer(HttpClient owner, HttpClient admin)
    {
        var application = await Submit(owner);
        var path = $"{Applications}/{application.GetProperty("id")}";
        await Write(admin, $"{path}/assign");
        foreach (var document in application.GetProperty("documents").EnumerateArray())
            await Write(admin, $"{Admin}/documents/{document.GetProperty("id")}/approve", new { reason = "Synthetic review" });
        await Write(admin, $"{path}/approve", new { reason = "Synthetic review" });
        return application.GetProperty("customerId").GetGuid();
    }

    private static async Task<JsonElement> CreateTicket(HttpClient admin, Guid customer) =>
        await TicketWrite(admin, Tickets, new { customerId = customer, subject = "Synthetic support request", categoryCode = "test_support", body = "Initial public message", reason = "Support" });

    private static async Task CreateTicketCategory(HttpClient admin) =>
        _ = await TicketWrite(admin, TicketCategories, new { code = "test_support", label = "Synthetic support", sortOrder = 1 });

    private async Task<SortedDictionary<string, string>> TicketFinancialSnapshot()
    {
        await using var connection = await api.Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync();
        await using var list = new NpgsqlCommand("""
            SELECT schemaname, tablename FROM pg_catalog.pg_tables
            WHERE schemaname IN ('ledger', 'credit', 'lending', 'payments', 'settlement', 'treasury')
              AND tablename NOT LIKE '%MigrationsHistory%'
            ORDER BY schemaname, tablename
            """, connection);
        var tables = new List<(string Schema, string Table)>();
        await using (var rows = await list.ExecuteReaderAsync())
            while (await rows.ReadAsync()) tables.Add((rows.GetString(0), rows.GetString(1)));
        Assert.NotEmpty(tables);
        var snapshot = new SortedDictionary<string, string>();
        foreach (var (schema, table) in tables)
        {
            var qualified = $"\"{schema.Replace("\"", "\"\"")}\".\"{table.Replace("\"", "\"\"")}\"";
            await using var query = new NpgsqlCommand($"SELECT md5(COALESCE(string_agg(row_to_json(t)::text, '' ORDER BY row_to_json(t)::text), '')) FROM {qualified} t", connection);
            snapshot[$"{schema}.{table}"] = (string)(await query.ExecuteScalarAsync())!;
        }
        return snapshot;
    }

    [Fact]
    public async Task Crm_ticket_migration_is_applied_and_idempotent()
    {
        var contextType = typeof(RY.Crm.CrmModule).Assembly.GetTypes()
            .Single(t => t.Name == "CrmDbContext" && t.IsSubclassOf(typeof(DbContext)));
        await using var scope = api.Services.CreateAsyncScope();
        var context = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
        Assert.NotEmpty(await context.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        await context.Database.MigrateAsync();
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task Crm_ticket_conversation_notes_history_and_customer_360_are_persisted_separately()
    {
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        using var owner = Browser();
        var customer = await ApprovedTicketCustomer(owner, admin);
        AllowCrm(actor, customer);
        var financialBefore = await TicketFinancialSnapshot();
        await CreateTicketCategory(admin);
        var created = await CreateTicket(admin, customer);
        var second = await CreateTicket(admin, customer);
        Assert.NotEqual(created.GetProperty("reference").GetString(), second.GetProperty("reference").GetString());
        var id = created.GetProperty("id").GetGuid();
        var version = created.GetProperty("version").GetInt32();
        var path = $"{Tickets}/{id:D}";
        var reply = await TicketWrite(admin, $"{path}/messages", new { body = "Public reply marker", version });
        var note = await TicketWrite(admin, $"{path}/internal-notes", new { body = "Private note marker", version = reply.GetProperty("version").GetInt32() });
        await TicketWrite(admin, $"{path}/assignment", new { operation = "claim", version = note.GetProperty("version").GetInt32() });

        var messages = await admin.GetStringAsync($"{path}/messages");
        var notes = await admin.GetStringAsync($"{path}/internal-notes");
        Assert.Contains("Initial public message", messages);
        Assert.Contains("Public reply marker", messages);
        Assert.DoesNotContain("Private note marker", messages);
        Assert.Contains("Private note marker", notes);
        Assert.DoesNotContain("Public reply marker", notes);
        Assert.Contains(id.ToString("D"), await admin.GetStringAsync($"{Crm}/customers/{customer:D}/sections/tickets"), StringComparison.OrdinalIgnoreCase);
        var history = await admin.GetFromJsonAsync<JsonElement>($"{path}/history?kind=assignment");
        Assert.NotEmpty(history.GetProperty("items").EnumerateArray());
        var page = await admin.GetFromJsonAsync<JsonElement>($"{Tickets}?customerId={customer:D}&page=1&pageSize=1");
        Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.True(page.GetProperty("hasMore").GetBoolean());
        var (fresh, reader) = await CrmStaff(admin, "TicketReader", "crm.tickets.read", "crm.tickets.supervise");
        using (fresh)
        {
            AllowCrm(reader, customer);
            Assert.Contains("Public reply marker", await fresh.GetStringAsync($"{path}/messages"));
            await Problem(await fresh.GetAsync($"{path}/internal-notes"), HttpStatusCode.Forbidden);
        }
        Assert.Equal(financialBefore, await TicketFinancialSnapshot());
    }

    [Fact]
    public async Task Crm_ticket_idempotency_and_optimistic_concurrency_preserve_one_public_reply()
    {
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        using var owner = Browser();
        var customer = await ApprovedTicketCustomer(owner, admin);
        AllowCrm(actor, customer);
        await CreateTicketCategory(admin);
        var created = await CreateTicket(admin, customer);
        var path = $"{Tickets}/{created.GetProperty("id").GetGuid():D}/messages";
        var version = created.GetProperty("version").GetInt32();
        var key = Guid.NewGuid();
        var body = new { body = "Idempotent reply marker", version };
        using var first = await TicketSend(admin, path, body, key);
        Assert.True(first.IsSuccessStatusCode);
        using var replay = await TicketSend(admin, path, body, key);
        Assert.True(replay.IsSuccessStatusCode);
        var nextVersion = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32();
        Assert.Equal(nextVersion,
            (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32());
        using var changed = await TicketSend(admin, path, new { body = "Different payload", version }, key);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        using var stale = await TicketSend(admin, path, new { body = "Stale payload", version }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var messages = await admin.GetStringAsync(path);
        Assert.Equal(1, messages.Split("Idempotent reply marker", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("Different payload", messages);
        Assert.DoesNotContain("Stale payload", messages);
        var results = await Task.WhenAll(
            TicketSend(admin, path, new { body = "Concurrent A", version = nextVersion }, Guid.NewGuid()),
            TicketSend(admin, path, new { body = "Concurrent B", version = nextVersion }, Guid.NewGuid()));
        try
        {
            Assert.Single(results, response => response.IsSuccessStatusCode);
            Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
            messages = await admin.GetStringAsync(path);
            Assert.NotEqual(messages.Contains("Concurrent A"), messages.Contains("Concurrent B"));
        }
        finally
        {
            foreach (var response in results) response.Dispose();
        }
    }

    [Fact]
    public async Task Crm_ticket_scope_permissions_classification_and_transitions_are_enforced()
    {
        using var admin = Browser(AdminOrigin);
        var actor = (await SuperAdmin(admin)).GetProperty("id").GetGuid();
        using var owner = Browser();
        var customer = await ApprovedTicketCustomer(owner, admin);
        AllowCrm(actor, customer);
        await CreateTicketCategory(admin);
        var created = await CreateTicket(admin, customer);
        var id = created.GetProperty("id").GetGuid();
        var path = $"{Tickets}/{id:D}";
        var version = created.GetProperty("version").GetInt32();
        var (reader, readerId) = await CrmStaff(admin, "TicketScopeReader", "crm.tickets.read");
        using (reader)
        {
            using var unscoped = await reader.GetAsync(path);
            Assert.False(unscoped.IsSuccessStatusCode);
            AllowCrm(readerId, customer);
            using var allowed = await reader.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            using var forbidden = await TicketSend(reader, $"{path}/messages", new { body = "Not permitted", version }, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            await Problem(await reader.GetAsync($"{path}/history"), HttpStatusCode.Forbidden);
        }

        using var invalid = await TicketSend(admin, $"{path}/transitions", new { action = "close", reason = "Invalid from new", version }, Guid.NewGuid());
        Assert.False(invalid.IsSuccessStatusCode);
        var classified = await TicketWrite(admin, $"{path}/classification", new { priority = "High", version }, HttpMethod.Put);
        var detail = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("High", detail.GetProperty("priority").GetString());
        var triaged = await TicketWrite(admin, $"{path}/transitions", new { action = "triage", version = classified.GetProperty("version").GetInt32() });
        detail = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Open", detail.GetProperty("status").GetString());
        using var stale = await TicketSend(admin, $"{path}/classification", new { priority = "Low", version = classified.GetProperty("version").GetInt32() }, Guid.NewGuid(), HttpMethod.Put);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.True(triaged.GetProperty("version").GetInt32() > version);
        var history = await admin.GetFromJsonAsync<JsonElement>($"{path}/history?kind=status");
        Assert.NotEmpty(history.GetProperty("items").EnumerateArray());
    }
}
