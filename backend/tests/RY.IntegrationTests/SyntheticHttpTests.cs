using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Net.Http.Headers;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    [Fact]
    public async Task Synthetic_http_requires_exact_authority_and_origin_and_preserves_sessions_and_csrf()
    {
        const string origin = "http://192.168.1.190:8081";
        await using var host = api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("DevelopmentAuth:SyntheticHttpEnabled", "true")
                .UseSetting("DevelopmentAuth:SyntheticHttpOrigin", origin).UseSetting("Cors:Origins", origin);
            foreach (var app in new[] { "Customer", "Merchant", "Gateway", "Admin" })
                builder.UseSetting($"Browser:{app}Origin", origin);
        });
        using var browser = host.CreateClient(new() { BaseAddress = new Uri(origin), AllowAutoRedirect = false });
        foreach (var wrongAuthority in new[] { "http://192.168.1.190", "http://192.168.1.191:8081", "https://192.168.1.190:8081" })
        {
            using var rejected = await browser.GetAsync(wrongAuthority + $"{Auth}/csrf");
            await Problem(rejected, HttpStatusCode.BadRequest, "SYNTHETIC_HTTP_AUTHORITY_REQUIRED");
            Assert.False(rejected.Headers.Contains("Set-Cookie"));
        }
        using var noOrigin = await browser.GetAsync($"{Auth}/csrf");
        await Problem(noOrigin, HttpStatusCode.Forbidden, "ORIGIN_DENIED");

        foreach (var candidate in new[] { "http://192.168.1.190", origin })
        {
            using var preflight = new HttpRequestMessage(HttpMethod.Options, $"{Auth}/otp/request");
            preflight.Headers.Add("Origin", candidate);
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            preflight.Headers.Add("Access-Control-Request-Headers", "X-CSRF-TOKEN");
            using var response = await browser.SendAsync(preflight);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            if (candidate == origin)
            {
                Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
                Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
            }
            else Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }

        browser.DefaultRequestHeaders.Add("Origin", origin);
        using var csrf = await browser.GetAsync($"{Auth}/csrf");
        csrf.EnsureSuccessStatusCode();
        AssertHttpCookie(csrf, "ry.csrf", SameSiteMode.Strict);
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();

        using var missingToken = await browser.PostAsJsonAsync($"{Auth}/otp/request", new { mobile = Mobile });
        await Problem(missingToken, HttpStatusCode.BadRequest, "CSRF_INVALID");
        browser.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token);
        using var challenge = await browser.PostAsJsonAsync($"{Auth}/otp/request", new { mobile = Mobile });
        challenge.EnsureSuccessStatusCode();
        var (challengeId, code) = await ReadChallenge(host, await challenge.Content.ReadFromJsonAsync<JsonElement>());
        using var signIn = await browser.PostAsJsonAsync($"{Auth}/otp/verify", new { challengeId, code });
        signIn.EnsureSuccessStatusCode();
        AssertHttpCookie(signIn, "ry.customer", SameSiteMode.Lax);
        Assert.True((await browser.GetFromJsonAsync<JsonElement>($"{Auth}/status")).GetProperty("authenticated").GetBoolean());
        using var admin = await browser.GetAsync($"{Admin}/customers");
        await Problem(admin, HttpStatusCode.Unauthorized);

        browser.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var missingLogoutToken = await browser.PostAsync($"{Auth}/logout", null);
        await Problem(missingLogoutToken, HttpStatusCode.BadRequest, "CSRF_INVALID");
        var sessionCsrf = await browser.GetFromJsonAsync<JsonElement>($"{Auth}/csrf");
        browser.DefaultRequestHeaders.Add("X-CSRF-TOKEN", sessionCsrf.GetProperty("token").GetString());
        browser.DefaultRequestHeaders.Remove("Origin");
        browser.DefaultRequestHeaders.Add("Origin", "http://192.168.1.190");
        using var wrongOrigin = await browser.PostAsync($"{Auth}/logout", null);
        await Problem(wrongOrigin, HttpStatusCode.Forbidden, "ORIGIN_DENIED");
        browser.DefaultRequestHeaders.Remove("Origin");
        browser.DefaultRequestHeaders.Add("Origin", origin);
        using var logout = await browser.PostAsync($"{Auth}/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.False((await browser.GetFromJsonAsync<JsonElement>($"{Auth}/status")).GetProperty("authenticated").GetBoolean());
    }

    private static void AssertHttpCookie(HttpResponseMessage response, string name, SameSiteMode sameSite)
    {
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie").Select(value => SetCookieHeaderValue.Parse(value)),
            value => value.Name == name);
        Assert.Equal("/", cookie.Path.Value);
        Assert.False(cookie.Domain.HasValue);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(sameSite, cookie.SameSite);
        Assert.False(cookie.Secure);
    }
}
