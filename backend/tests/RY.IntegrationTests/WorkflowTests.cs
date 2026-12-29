using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RY.Api;
using RY.Identity;
using RY.Identity.Contracts;

namespace RY.IntegrationTests;

[Collection(nameof(PostgresFixture))]
public sealed partial class WorkflowTests(PostgresFixture database) : IAsyncLifetime
{
    private const string CustomerOrigin = "http://localhost:5173";
    private const string MerchantOrigin = "http://localhost:5174";
    private const string AdminOrigin = "http://localhost:5176";
    private const string Auth = "/api/v1/auth/customer";
    private const string Staff = "/api/v1/auth/admin";
    private const string MerchantAuth = "/api/v1/auth/merchant";
    private const string Admin = "/api/v1/admin";
    private const string Me = "/api/v1/customers/me";
    private const string Mobile = "09120000001";
    private readonly Clock clock = new();
    private Factory api = null!;
    private readonly string scenario = $"scenario_{Guid.NewGuid():N}";
    private string? scenarioConnection;

    private sealed class Clock : TimeProvider
    {
        private TimeSpan offset;
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + offset;
        public void Advance(int seconds) => offset += TimeSpan.FromSeconds(seconds);
    }

    private sealed class Factory(string connection, Clock clock) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:Postgres", connection)
            .UseSetting("Cors:Origins", $"{CustomerOrigin},{AdminOrigin},{MerchantOrigin}")
            .UseSetting("DevelopmentAuth:Enabled", "true")
            .UseSetting("Orders:WorkerEnabled", "false")
            .UseSetting("Payments:WorkerEnabled", "false")
            .UseSetting("Payments:ResolutionWorkerEnabled", "false")
            .UseSetting("Lending:WorkerEnabled", "false")
            .UseSetting("Settlement:WorkerEnabled", "false")
            .UseSetting("Treasury:WorkerEnabled", "false")
            .UseSetting("Collections:WorkerEnabled", "false")
            .UseSetting("Documents:MaxBytes", "1048576")
            .ConfigureServices(services => services.AddSingleton<TimeProvider>(clock));
    }

    public async Task InitializeAsync()
    {
        // Isolate rate counters, uniqueness constraints and the last-super-admin invariant.
        var db = new NpgsqlConnectionStringBuilder(database.Connection) { Database = scenario };
        await using var connection = new NpgsqlConnection(database.Connection);
        await connection.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE {db.Database}", connection);
        await create.ExecuteNonQueryAsync();
        scenarioConnection = db.ConnectionString;
        api = new Factory(db.ConnectionString, clock);
        await ModuleRegistry.MigrateAsync(api.Services, api.Services.GetRequiredService<IHostEnvironment>(), default);
    }

    public async Task DisposeAsync()
    {
        if (api is not null) await api.DisposeAsync();
        if (scenarioConnection is null) return;
        await using var pool = new NpgsqlConnection(scenarioConnection);
        NpgsqlConnection.ClearPool(pool);
        await using var connection = new NpgsqlConnection(database.Connection);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE {scenario} WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Concurrent_provisioners_share_one_durable_identity_link()
    {
        var identity = Guid.NewGuid();
        const string mobile = "+989120000001";
        async Task<Guid> Ensure()
        {
            await using var scope = api.Services.CreateAsyncScope();
            using var transaction = BrowserSecurity.Begin();
            var provisioner = scope.ServiceProvider.GetRequiredService<ICustomerProvisioner>();
            var id = await provisioner.EnsureAsync(identity, mobile, default);
            transaction.Complete();
            return id;
        }

        var links = await Task.WhenAll(Ensure(), Ensure());
        Assert.Equal(links[0], links[1]);
        await using var query = api.Services.GetRequiredService<NpgsqlDataSource>().CreateCommand(
            "SELECT id, identity_id, mobile FROM customers.customers");
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        Assert.Equal(links[0], rows.GetGuid(0));
        Assert.Equal(identity, rows.GetGuid(1));
        Assert.Equal(mobile, rows.GetString(2));
        Assert.False(await rows.ReadAsync());
    }

    private HttpClient Browser(string origin = CustomerOrigin)
    {
        var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("Origin", origin);
        return client;
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, object? body = null,
        HttpMethod? method = null)
    {
        var auth = client.DefaultRequestHeaders.GetValues("Origin").Single() switch
        {
            AdminOrigin => Staff,
            MerchantOrigin => MerchantAuth,
            CustomerOrigin or RealCustomerOrigin => Auth,
            var origin => throw new InvalidOperationException($"No test authentication context for {origin}.")
        };
        var csrf = await client.GetFromJsonAsync<JsonElement>($"{auth}/csrf");
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path)
        {
            Content = body switch { null => null, HttpContent content => content, _ => JsonContent.Create(body) }
        };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Write(HttpClient client, string path, object? body = null,
        HttpMethod? method = null)
    {
        using var response = await Send(client, path, body, method);
        Assert.True(response.IsSuccessStatusCode, $"{method ?? HttpMethod.Post} {path}: {(int)response.StatusCode}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task Problem(HttpResponseMessage response, HttpStatusCode expected, string? code = null)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
        var actual = body.GetProperty("code").GetString();
        Assert.False(string.IsNullOrWhiteSpace(actual));
        if (code != null) Assert.Equal(code, actual);
    }

    private async Task<(Guid Id, string Code)> Challenge(HttpClient browser, string mobile = Mobile)
    {
        var result = await Write(browser, $"{Auth}/otp/request", new { mobile });
        return await ReadChallenge(api, result);
    }

    private static async Task<(Guid Id, string Code)> ReadChallenge(WebApplicationFactory<Program> host, JsonElement result)
    {
        var id = result.GetProperty("challengeId").GetGuid();
        Assert.False(result.TryGetProperty("code", out _));
        await using var scope = host.Services.CreateAsyncScope();
        using var transaction = BrowserSecurity.Begin();
        var code = await IdentityModule.ReadDevOtpAsync(scope.ServiceProvider, id);
        transaction.Complete();
        Assert.NotNull(code);
        Assert.True(code.Length == 6 && code.All(char.IsAsciiDigit));
        return (id, code);
    }

    private async Task<JsonElement> Login(HttpClient client, string mobile = Mobile)
    {
        var (challengeId, code) = await Challenge(client, mobile);
        return await Write(client, $"{Auth}/otp/verify", new { challengeId, code });
    }

    private static string Password() => $"Aa7!{Guid.NewGuid():N}";

    private async Task<JsonElement> SuperAdmin(HttpClient admin)
    {
        var password = Password();
        await using var scope = api.Services.CreateAsyncScope();
        Guid id;
        using (var transaction = BrowserSecurity.Begin())
        {
            id = await IdentityModule.CreateDevAdminAsync(scope.ServiceProvider, "manager", password);
            transaction.Complete();
        }
        var me = await StaffLogin(admin, "manager", password);
        Assert.Equal(id, me.GetProperty("id").GetGuid());
        Assert.Contains("SuperAdmin", me.GetProperty("roles").Deserialize<string[]>()!);
        return me;
    }

    private static async Task<JsonElement> StaffLogin(HttpClient client, string username, string password)
    {
        var initial = await Write(client, $"{Staff}/login", new { username, password });
        Assert.True(initial.GetProperty("mustChangePassword").GetBoolean());
        await Problem(await client.GetAsync($"{Admin}/customers"), HttpStatusCode.Forbidden);
        var me = await Write(client, $"{Staff}/change-password", new { currentPassword = password, newPassword = Password() });
        Assert.False(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.NotEqual(initial.GetProperty("sessionId").GetGuid(), me.GetProperty("sessionId").GetGuid());
        return me;
    }
}
