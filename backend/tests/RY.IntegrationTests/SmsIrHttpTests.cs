using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using RY.Api;
using RY.Identity;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string RealCustomerOrigin = "https://customer.example";
    private const string RealMerchantOrigin = "https://merchant.example";
    private const string RealGatewayOrigin = "https://gateway.example";
    private const string RealAdminOrigin = "https://admin.example";
    private const string TestProxy = "192.0.2.10";
    private const string TestClient = "198.51.100.10";

    private sealed class ProxyPeer : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(TestProxy);
                await proceed();
            });
            next(app);
        };
    }

    private sealed class SmsHandler(bool accepted = true, bool block = false) : HttpMessageHandler
    {
        internal readonly ConcurrentQueue<string> Messages = new();
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.sms.ir/v1/send/bulk", request.RequestUri!.ToString());
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Messages.Enqueue(body.GetProperty("messageText").GetString()!);
            Entered.TrySetResult();
            if (block) await Release.Task.WaitAsync(ct);
            return new HttpResponseMessage(accepted ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable)
            {
                Content = JsonContent.Create(new { status = 1, data = new { packId = Guid.NewGuid(), messageIds = new[] { 123 } } })
            };
        }
    }

    private sealed class FakeSmsFactory(SmsHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("SmsIrOtp", name);
            return new HttpClient(handler, disposeHandler: false);
        }
    }

    private WebApplicationFactory<Program> RealSms(SmsHandler handler, int maxIp = 60, int maxGlobal = 100) =>
        api.WithWebHostBuilder(builder => builder
            .UseSetting("Sms:Provider", "SmsIr")
            .UseSetting("Sms:SmsIr:ApiKey", "synthetic-test-key")
            .UseSetting("Sms:SmsIr:LineNumber", "30001234")
            .UseSetting("ForwardedHeaders:KnownProxies", TestProxy)
            .UseSetting("Browser:CustomerOrigin", RealCustomerOrigin)
            .UseSetting("Browser:MerchantOrigin", RealMerchantOrigin)
            .UseSetting("Browser:GatewayOrigin", RealGatewayOrigin)
            .UseSetting("Browser:AdminOrigin", RealAdminOrigin)
            .UseSetting("Cors:Origins", $"{RealCustomerOrigin},{RealMerchantOrigin},{RealGatewayOrigin},{RealAdminOrigin}")
            .UseSetting("Identity:Otp:MaxPerIp", maxIp.ToString())
            .UseSetting("Identity:Otp:MaxGlobalPerHour", maxGlobal.ToString())
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHttpClientFactory>();
                services.AddSingleton<IHttpClientFactory>(new FakeSmsFactory(handler));
                services.AddTransient<IStartupFilter, ProxyPeer>();
            }));

    private static HttpClient RealBrowser(WebApplicationFactory<Program> host, string source = TestClient)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("Origin", RealCustomerOrigin);
        client.DefaultRequestHeaders.Add("X-Forwarded-For", source);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        return client;
    }

    [Fact]
    public async Task Real_sms_rejects_http_forwarding_before_any_send()
    {
        using var handler = new SmsHandler();
        await using var host = RealSms(handler);
        using var browser = RealBrowser(host);
        browser.DefaultRequestHeaders.Remove("X-Forwarded-Proto");
        browser.DefaultRequestHeaders.Add("X-Forwarded-Proto", "http");
        using var rejected = await browser.GetAsync($"{Auth}/csrf");
        await Problem(rejected, HttpStatusCode.BadRequest, "HTTPS_REQUIRED");
        Assert.Empty(handler.Messages);
    }

    private static string SentCode(SmsHandler handler)
    {
        var message = Assert.Single(handler.Messages);
        var match = Regex.Match(message, @"(?<!\d)\d{6}(?!\d)");
        Assert.True(match.Success);
        return match.Value;
    }

    [Fact]
    public async Task Real_sms_concurrent_duplicate_reserves_once_and_verified_code_cannot_be_replayed()
    {
        using var handler = new SmsHandler(block: true);
        await using var host = RealSms(handler);
        using var first = RealBrowser(host);
        using var second = RealBrowser(host);
        var pending = Send(first, $"{Auth}/otp/request", new { mobile = Mobile });
        try
        {
            await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var duplicate = await Send(second, $"{Auth}/otp/request", new { mobile = "+989120000001" });
            await Problem(duplicate, HttpStatusCode.TooManyRequests, "otp.rate_limited");
        }
        finally { handler.Release.TrySetResult(); }
        using var issued = await pending;
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var challenge = await issued.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(challenge.TryGetProperty("code", out _));
        var challengeId = challenge.GetProperty("challengeId").GetGuid();
        var code = SentCode(handler);
        await using (var scope = host.Services.CreateAsyncScope())
            await Assert.ThrowsAsync<InvalidOperationException>(() => IdentityModule.ReadDevOtpAsync(scope.ServiceProvider, challengeId));
        using var verified = await Send(first, $"{Auth}/otp/verify", new { challengeId, code });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync(Me)).StatusCode);
        using var replay = await Send(second, $"{Auth}/otp/verify", new { challengeId, code });
        await Problem(replay, HttpStatusCode.BadRequest, "otp.invalid");
        await Problem(await second.GetAsync(Me), HttpStatusCode.Unauthorized);
        Assert.Single(handler.Messages);
    }

    [Fact]
    public async Task Failed_real_sms_stays_closed_and_consumes_cooldown()
    {
        using var handler = new SmsHandler(accepted: false);
        await using var host = RealSms(handler);
        using var browser = RealBrowser(host);
        using var failed = await Send(browser, $"{Auth}/otp/request", new { mobile = Mobile });
        await Problem(failed, HttpStatusCode.ServiceUnavailable, "otp.unavailable");
        Assert.NotNull(failed.Headers.RetryAfter);
        var code = SentCode(handler);
        await using var query = host.Services.GetRequiredService<NpgsqlDataSource>().CreateCommand(
            "SELECT id, closed_at, delivery FROM identity.otp_challenges");
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        var challengeId = rows.GetGuid(0);
        Assert.False(rows.IsDBNull(1));
        Assert.True(rows.IsDBNull(2));
        Assert.False(await rows.ReadAsync());
        await rows.DisposeAsync();
        using var verify = await Send(browser, $"{Auth}/otp/verify", new { challengeId, code });
        await Problem(verify, HttpStatusCode.BadRequest, "otp.invalid");
        using var retry = await Send(browser, $"{Auth}/otp/request", new { mobile = Mobile });
        await Problem(retry, HttpStatusCode.TooManyRequests, "otp.rate_limited");
        Assert.NotNull(retry.Headers.RetryAfter);
        Assert.Single(handler.Messages);
    }

    [Fact]
    public async Task Suspending_and_reactivating_customer_invalidates_pending_real_sms()
    {
        using var initialHandler = new SmsHandler();
        await using var initialHost = RealSms(initialHandler);
        using var customer = RealBrowser(initialHost);
        var challenge = await Write(customer, $"{Auth}/otp/request", new { mobile = Mobile });
        var challengeId = challenge.GetProperty("challengeId").GetGuid();
        await Write(customer, $"{Auth}/otp/verify", new { challengeId, code = SentCode(initialHandler) });
        var profile = await customer.GetFromJsonAsync<JsonElement>(Me);
        var customerId = profile.GetProperty("id").GetGuid();
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        clock.Advance(61);

        using var pendingHandler = new SmsHandler(block: true);
        await using var pendingHost = RealSms(pendingHandler);
        using var requester = RealBrowser(pendingHost);
        var pending = Send(requester, $"{Auth}/otp/request", new { mobile = Mobile });
        try
        {
            await pendingHandler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await Write(admin, $"{Admin}/customers/{customerId}/suspend", new { reason = "Synthetic suspension" });
            await Write(admin, $"{Admin}/customers/{customerId}/activate", new { reason = "Synthetic activation" });
        }
        finally { pendingHandler.Release.TrySetResult(); }
        using var result = await pending;
        await Problem(result, HttpStatusCode.ServiceUnavailable, "otp.unavailable");
        Assert.Single(pendingHandler.Messages);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(60, 1)]
    public async Task Failed_real_sms_consumes_ip_and_global_budgets(int maxIp, int maxGlobal)
    {
        using var handler = new SmsHandler(accepted: false);
        await using var host = RealSms(handler, maxIp, maxGlobal);
        using var browser = RealBrowser(host);
        using var failed = await Send(browser, $"{Auth}/otp/request", new { mobile = Mobile });
        await Problem(failed, HttpStatusCode.ServiceUnavailable, "otp.unavailable");
        using var next = RealBrowser(host, maxGlobal == 1 ? "198.51.100.11" : TestClient);
        using var limited = await Send(next, $"{Auth}/otp/request", new { mobile = "09120000002" });
        await Problem(limited, HttpStatusCode.TooManyRequests, "otp.rate_limited");
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Single(handler.Messages);
    }
}
