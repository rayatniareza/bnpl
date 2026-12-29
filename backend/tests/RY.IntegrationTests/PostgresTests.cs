using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RY.Api;
using RY.Identity;
using Testcontainers.PostgreSql;

namespace RY.IntegrationTests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:17").Build();
    public string Connection => database.GetConnectionString();
    public async Task InitializeAsync()
    {
        await database.StartAsync();
        await using var connection = new NpgsqlConnection(Connection);
        await connection.OpenAsync();
        await using var ready = new NpgsqlCommand("SELECT NOT pg_is_in_recovery()", connection);
        Assert.Equal(true, await ready.ExecuteScalarAsync());
    }
    public Task DisposeAsync() => database.DisposeAsync().AsTask();
}

[CollectionDefinition(nameof(PostgresFixture))]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;

[Collection(nameof(PostgresFixture))]
public sealed class PostgresTests(PostgresFixture database)
{
    private const string Allowed = "https://customer.example";
    private static readonly (string Module, int Count)[] Histories =
        [("Identity", 4), ("Customers", 3), ("Audit", 1), ("Merchants", 1), ("Organizations", 1), ("Ledger", 2),
            ("Products", 1), ("Risk", 1), ("Credit", 2), ("Payments", 3), ("Orders", 5), ("Lending", 3), ("Settlement", 2), ("Treasury", 1), ("Reconciliation", 2), ("Notifications", 1), ("Collections", 1)];

    private sealed class Factory(string connection, string environment = "Development") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:Postgres", connection)
            .UseSetting("Cors:Origins", Allowed)
            .UseSetting("DevelopmentAuth:Enabled", "true")
            .UseSetting("Diagnostics:Enabled", "true");
    }

    [Fact]
    public async Task Admin_preflight_permits_antiforgery_and_idempotency_headers()
    {
        await using var api = new Factory(database.Connection);
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/admin/finance/journals");
        request.Headers.Add("Origin", Allowed);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "idempotency-key,x-csrf-token,content-type");
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var headers = string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers"));
        Assert.Contains("Idempotency-Key", headers, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("X-CSRF-TOKEN", headers, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Initial_migrations_are_isolated_and_repeatable()
    {
        await using var api = new Factory(database.Connection);
        var env = api.Services.GetRequiredService<IHostEnvironment>();
        await using var connection = new NpgsqlConnection(database.Connection);
        await connection.OpenAsync();
        for (var pass = 0; pass < 2; pass++)
        {
            await ModuleRegistry.MigrateAsync(api.Services, env, default);
            await using var scope = api.Services.CreateAsyncScope();
            foreach (var (module, count) in Histories)
            {
                var schema = module.ToLowerInvariant();
                var assembly = System.Reflection.Assembly.Load($"RY.{module}");
                var contextType = Assert.Single(assembly.GetTypes(), t => t.IsSubclassOf(typeof(DbContext)));
                var context = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
                var expected = context.Database.GetMigrations().ToArray();
                Assert.Equal(count, expected.Length);
                Assert.False(context.Database.HasPendingModelChanges(), module);
                Assert.All(context.Model.GetEntityTypes(), entity => Assert.Equal(schema, entity.GetSchema()));
                await using var history = new NpgsqlCommand(
                    $"SELECT array_agg(\"MigrationId\" ORDER BY \"MigrationId\") FROM {schema}.migration_history", connection);
                Assert.Equal(expected, Assert.IsType<string[]>(await history.ExecuteScalarAsync()));
            }
        }
        await using var foreignKeys = new NpgsqlCommand("""
            SELECT count(*) FROM pg_constraint fk
            JOIN pg_class source ON source.oid = fk.conrelid
            JOIN pg_class target ON target.oid = fk.confrelid
            WHERE fk.contype = 'f' AND source.relnamespace <> target.relnamespace
            """, connection);
        Assert.Equal(0L, await foreignKeys.ExecuteScalarAsync());
        await using var shared = new NpgsqlCommand("SELECT count(*) FROM pg_tables WHERE schemaname='public'", connection);
        Assert.Equal(0L, await shared.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Api_serves_safe_metadata_health_registry_and_docs()
    {
        await using var api = new Factory(database.Connection);
        using var client = api.CreateClient();
        foreach (var route in new[] { "/health/live", "/health/ready" })
            Assert.Equal("Healthy", (await client.GetFromJsonAsync<JsonElement>(route)).GetProperty("status").GetString());
        var info = await client.GetFromJsonAsync<JsonElement>("/api/v1/system/info");
        Assert.Equal(5, info.EnumerateObject().Count());
        Assert.Equal("RY BNPL", info.GetProperty("product").GetString());
        Assert.Equal("Development", info.GetProperty("environment").GetString());
        Assert.Equal(TimeSpan.Zero, info.GetProperty("serverTimeUtc").GetDateTimeOffset().Offset);
        var version = await client.GetFromJsonAsync<JsonElement>("/api/v1/system/version");
        Assert.Equal(version.GetProperty("version").GetString(), info.GetProperty("version").GetString());
        var modules = await client.GetFromJsonAsync<ModuleInfo[]>("/api/v1/system/modules");
        Assert.NotNull(modules);
        Assert.Equal(19, modules.Length);
        Assert.Equal(modules.Length, modules.Select(m => m.Schema).Distinct().Count());
        foreach (var (module, _) in Histories)
            Assert.Contains(new ModuleInfo(module, module.ToLowerInvariant(), "Foundation"), modules);
        Assert.Contains(new ModuleInfo("Crm", "crm", "ReadOnly"), modules);
        Assert.All(modules.Where(m => m.Name != "Crm" && Histories.All(h => h.Module != m.Name)), m => Assert.Equal("Planned", m.Status));
        var swagger = await client.GetFromJsonAsync<JsonElement>("/swagger/v1/swagger.json");
        Assert.True(swagger.GetProperty("paths").TryGetProperty("/health/ready", out _));
        Assert.Contains("Swagger UI", await client.GetStringAsync("/swagger"));
    }

    [Theory]
    [InlineData(Allowed, true)]
    [InlineData("https://other.example", false)]
    public async Task Cors_and_correlation(string origin, bool allowed)
    {
        await using var api = new Factory(database.Connection);
        using var client = api.CreateClient();
        var id = Guid.NewGuid().ToString();
        client.DefaultRequestHeaders.Add("Origin", origin);
        client.DefaultRequestHeaders.Add("X-Correlation-ID", id);
        var response = await client.GetAsync("/api/v1/system/info");
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Equal(id, response.Headers.GetValues("X-Correlation-ID").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Readiness_fails_without_affecting_liveness_or_leaking_details()
    {
        var offline = new NpgsqlConnectionStringBuilder(database.Connection) { Host = "127.0.0.1", Port = 1, Timeout = 1 };
        await using var api = new Factory(offline.ConnectionString);
        using var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        var failed = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal("application/problem+json", failed.Content.Headers.ContentType!.MediaType);
        var error = await failed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(503, error.GetProperty("status").GetInt32());
        Assert.Equal("DEPENDENCY_UNAVAILABLE", error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(error.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("127.0.0.1", error.ToString());
        Assert.DoesNotContain(offline.Password!, error.ToString());
    }

    [Fact]
    public async Task Production_never_exposes_development_routes_or_migrations()
    {
        await using var api = new Factory(database.Connection, "Production");
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        foreach (var path in new[] { "/swagger", "/swagger/v1/swagger.json", "/api/v1/system/modules" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("NOT_FOUND", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => ModuleRegistry.MigrateAsync(api.Services,
            api.Services.GetRequiredService<IHostEnvironment>(), default));
        client.DefaultRequestHeaders.Add("Origin", Allowed);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/v1/auth/customer/otp/request",
            new { mobile = "09120000001" })).StatusCode);
        foreach (var path in new[] { "/api/v1/auth/merchant/status", "/api/v1/merchant/memberships",
                     "/api/v1/admin/merchants", "/api/v1/admin/organizations", "/api/v1/customers/me/organizations" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        await using var scope = api.Services.CreateAsyncScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() => IdentityModule.ReadDevOtpAsync(scope.ServiceProvider, Guid.NewGuid()));
    }
}
