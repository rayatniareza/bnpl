using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    [Fact]
    public async Task Private_routes_require_credentials_for_the_correct_application()
    {
        using var browser = Browser();
        using var anonymous = Browser(AdminOrigin);
        await Problem(await anonymous.GetAsync($"{Admin}/customers"), HttpStatusCode.Unauthorized);
        await Problem(await browser.GetAsync(Me), HttpStatusCode.Unauthorized);
        await Problem(await browser.GetAsync($"{Auth}/me"), HttpStatusCode.Unauthorized);
        await Login(browser);
        await Problem(await browser.GetAsync($"{Admin}/customers"), HttpStatusCode.Forbidden, "ORIGIN_DENIED");
        browser.DefaultRequestHeaders.Remove("Origin");
        browser.DefaultRequestHeaders.Add("Origin", AdminOrigin);
        foreach (var route in new[] { $"{Staff}/me", $"{Admin}/customers", $"{Admin}/users", $"{Admin}/audit-events" })
            await Problem(await browser.GetAsync(route), HttpStatusCode.Unauthorized);
        await SuperAdmin(browser);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(browser, $"{Staff}/logout")).StatusCode);
        await Problem(await browser.GetAsync($"{Admin}/customers"), HttpStatusCode.Unauthorized);
        browser.DefaultRequestHeaders.Remove("Origin");
        browser.DefaultRequestHeaders.Add("Origin", CustomerOrigin);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(Me)).StatusCode);
    }

    [Fact]
    public async Task Missing_or_invalid_csrf_cannot_mutate_authenticated_profile()
    {
        using var customer = Browser();
        await Login(customer);
        var before = await customer.GetFromJsonAsync<JsonElement>(Me);
        foreach (var token in new[] { null, "invalid" })
        {
            if (token != null) customer.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token);
            await Problem(await customer.PutAsJsonAsync($"{Me}/profile", Profile), HttpStatusCode.BadRequest, "CSRF_INVALID");
        }
        customer.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var after = await customer.GetFromJsonAsync<JsonElement>(Me);
        Assert.Equal(before.GetProperty("version").GetInt32(), after.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, after.GetProperty("firstName").ValueKind);
    }

    [Fact]
    public async Task Concurrent_first_verification_creates_one_session_and_one_customer_then_reuses_profile()
    {
        using var a = Browser();
        using var b = Browser();
        var (challengeId, code) = await Challenge(a);
        var verify = $"{Auth}/otp/verify";
        var responses = await Task.WhenAll(Send(a, verify, new { challengeId, code }), Send(b, verify, new { challengeId, code }));
        var success = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        await Problem(Assert.Single(responses, r => r != success), HttpStatusCode.BadRequest, "otp.invalid");
        var first = success == responses[0] ? a : b;
        var second = first == a ? b : a;
        var identity = await success.Content.ReadFromJsonAsync<JsonElement>();
        var person = await first.GetFromJsonAsync<JsonElement>(Me);
        Assert.NotEqual(identity.GetProperty("id").GetGuid(), person.GetProperty("id").GetGuid());
        Assert.Single((await first.GetFromJsonAsync<JsonElement[]>($"{Auth}/sessions"))!);
        await Problem(await Send(second, verify, new { challengeId, code }), HttpStatusCode.BadRequest, "otp.invalid");
        await Problem(await second.GetAsync(Me), HttpStatusCode.Unauthorized);

        clock.Advance(61);
        var repeated = await Login(second, "+989120000001");
        Assert.Equal(identity.GetProperty("id").GetGuid(), repeated.GetProperty("id").GetGuid());
        var same = await second.GetFromJsonAsync<JsonElement>(Me);
        Assert.Equal(person.GetProperty("id").GetGuid(), same.GetProperty("id").GetGuid());
        Assert.Equal(person.GetProperty("customerNumber").GetString(), same.GetProperty("customerNumber").GetString());
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var page = await admin.GetFromJsonAsync<JsonElement>($"{Admin}/customers");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(2, (await second.GetFromJsonAsync<JsonElement[]>($"{Auth}/sessions"))!.Length);
        var session = identity.GetProperty("sessionId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await Send(second, $"{Auth}/sessions/{session}", method: HttpMethod.Delete)).StatusCode);
        await Problem(await first.GetAsync(Me), HttpStatusCode.Unauthorized);
        Assert.Single((await second.GetFromJsonAsync<JsonElement[]>($"{Auth}/sessions"))!);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(second, $"{Auth}/logout-all")).StatusCode);
        await Problem(await second.GetAsync(Me), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Cooldown_and_expiry_are_server_enforced()
    {
        using var customer = Browser();
        var (challengeId, code) = await Challenge(customer);
        var retry = await Send(customer, $"{Auth}/otp/resend", new { challengeId });
        await Problem(retry, HttpStatusCode.TooManyRequests, "otp.rate_limited");
        Assert.NotNull(retry.Headers.RetryAfter);
        clock.Advance(121);
        await Problem(await Send(customer, $"{Auth}/otp/verify", new { challengeId, code }),
            HttpStatusCode.BadRequest, "otp.expired");
        await Problem(await customer.GetAsync(Me), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Invalid_credentials_do_not_leak_into_problem_details_or_request_logs()
    {
        using var customer = Browser();
        using var admin = Browser(AdminOrigin);
        var password = Password();
        var original = Console.Out;
        using var capture = new StringWriter();
        var correlation = Guid.NewGuid().ToString();
        admin.DefaultRequestHeaders.Add("X-Correlation-ID", correlation);
        string output;
        try
        {
            Console.SetOut(capture);
            var (challengeId, code) = await Challenge(customer);
            var invalid = code == "123456" ? "654321" : "123456";
            var otp = await Send(customer, $"{Auth}/otp/verify", new { challengeId, code = invalid });
            await Problem(otp, HttpStatusCode.BadRequest, "otp.invalid");
            var login = await Send(admin, $"{Staff}/login", new { username = "manager", password });
            await Problem(login, HttpStatusCode.Unauthorized, "auth.invalid_credentials");
            Assert.Contains(correlation, capture.ToString());
            output = capture + await otp.Content.ReadAsStringAsync() + await login.Content.ReadAsStringAsync();
            Assert.False(output.Contains($"\"{code}\"") || output.Contains($"\"{invalid}\""));
        }
        finally { Console.SetOut(original); }
        foreach (var sensitive in new[] { password, Mobile, "+989120000001", "NpgsqlException", "StackTrace" })
            Assert.False(output.Contains(sensitive, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Last_active_super_admin_cannot_be_demoted_or_suspended()
    {
        using var admin = Browser(AdminOrigin);
        var me = await SuperAdmin(admin);
        var path = $"{Admin}/users/{me.GetProperty("id").GetGuid()}";
        var version = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("version").GetString();
        await Problem(await Send(admin, $"{path}/roles", new { roles = new[] { "CustomerSupport" }, version }, HttpMethod.Put),
            HttpStatusCode.Conflict, "identity.last_super_admin");
        await Problem(await Send(admin, $"{path}/suspend", new { reason = "Synthetic suspension", version }),
            HttpStatusCode.Conflict, "identity.last_super_admin");
        var unchanged = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.False(unchanged.GetProperty("suspended").GetBoolean());
        Assert.Contains("SuperAdmin", unchanged.GetProperty("roles").Deserialize<string[]>()!);
    }
}
