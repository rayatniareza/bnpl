using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RY.Identity.Infrastructure;

namespace RY.UnitTests;

public sealed class SmsIrTests
{
    private const string Pack = "2b99e63c-9bf8-4a21-9bfe-3f72dc1b46f1";
    private static readonly SmsSettings Settings = new()
    {
        Provider = "SmsIr", SmsIr = new() { ApiKey = "test-key", LineNumber = "30004505000017" }
    };

    [Theory]
    [InlineData("012345", 120, "2")]
    [InlineData("90817263", 300, "5")]
    public void Message_is_exact_and_uses_configured_code_and_expiry(string code, int seconds, string minutes)
    {
        var text = OtpText.Format(code, seconds);
        Assert.Equal($"کد ورود شما به رای: {code}\n\nاعتبار کد: {minutes} دقیقه\n\nاین کد را در اختیار دیگران قرار ندهید.", text);
        Assert.InRange(text.Length, 71, 134); // Two typical concatenated Unicode SMS segments.
    }

    [Theory]
    [InlineData("Mock", "", "", true)]
    [InlineData("SmsIr", "", "300000000000", false)]
    [InlineData("SmsIr", "bad\r\nheader", "300000000000", false)]
    [InlineData("SmsIr", "test-key", "", false)]
    [InlineData("SmsIr", "test-key", "0", false)]
    [InlineData("SmsIr", "test-key", "not-a-number", false)]
    [InlineData("SmsIr", "test-key", "300000000000", true)]
    [InlineData("Unrecognized", "test-key", "300000000000", false)]
    public void Settings_never_fall_back(string provider, string key, string line, bool valid) =>
        Assert.Equal(valid, new SmsSettings { Provider = provider, SmsIr = new() { ApiKey = key, LineNumber = line } }.Valid);

    [Fact]
    public async Task Bulk_request_uses_exact_wire_contract_and_one_local_recipient()
    {
        var text = OtpText.Format("012345", 120);
        using var handler = new Stub(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(new Uri("https://api.sms.ir/v1/send/bulk"), request.RequestUri);
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("X-API-KEY")));
            Assert.Equal("application/json", Assert.Single(request.Headers.Accept).MediaType);
            Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
            using var json = JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
            var body = json.RootElement;
            Assert.Equal(4, body.EnumerateObject().Count());
            Assert.Equal(30004505000017L, body.GetProperty("lineNumber").GetInt64());
            Assert.Equal(text, body.GetProperty("messageText").GetString());
            Assert.Equal("09123456789", Assert.Single(body.GetProperty("mobiles").EnumerateArray()).GetString());
            Assert.Equal(JsonValueKind.Null, body.GetProperty("sendDateTime").ValueKind);
            return Response(HttpStatusCode.OK, Success("42"));
        });
        using var http = new HttpClient(handler);
        var result = await new SmsIr(http, Options.Create(Settings)).SubmitAsync("+۹۸۹۱۲۳۴۵۶۷۸۹", text, default);
        Assert.Equal(new SmsResult(SmsSubmission.Accepted, 200, 1, Guid.Parse(Pack), 42), result);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(200, 102, "InsufficientBalance")]
    [InlineData(400, 102, "InsufficientBalance")]
    [InlineData(401, 10, "InvalidKey")]
    [InlineData(400, 101, "InvalidLine")]
    [InlineData(200, 104, "InvalidRecipientOrText")]
    [InlineData(200, 117, "Rejected")]
    [InlineData(200, 20, "RateLimited")]
    [InlineData(429, 1, "RateLimited")]
    [InlineData(500, 1, "HttpError")]
    public async Task Submission_checks_both_statuses_and_does_not_retry(int httpCode, int appCode, string result)
    {
        using var handler = new Stub((_, _) => Task.FromResult(Response((HttpStatusCode)httpCode,
            $$"""{"status":{{appCode}},"message":"not logged","data":null}""")));
        using var http = new HttpClient(handler);
        var actual = await new SmsIr(http, Options.Create(Settings)).SubmitAsync("09123456789", "text", default);
        Assert.Equal(result, actual.Status.ToString());
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("0", "RecipientRestricted")]
    [InlineData("null", "InvalidRecipientOrText")]
    [InlineData("", "Uncertain")]
    [InlineData("1,2", "Uncertain")]
    public async Task Success_envelope_is_not_enough_without_accepted_recipient(string ids, string expected)
    {
        using var handler = new Stub((_, _) => Task.FromResult(Response(HttpStatusCode.OK, Success(ids))));
        using var http = new HttpClient(handler);
        var result = await new SmsIr(http, Options.Create(Settings)).SubmitAsync("09123456789", "text", default);
        Assert.Equal(expected, result.Status.ToString());
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Network_errors_and_timeouts_are_not_retried(bool timeout)
    {
        using var handler = new Stub(async (_, ct) =>
        {
            if (timeout) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new HttpRequestException("synthetic failure");
        });
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(100) };
        var result = await new SmsIr(http, Options.Create(Settings)).SubmitAsync("09123456789", "text", default);
        Assert.Equal(timeout ? SmsSubmission.Timeout : SmsSubmission.NetworkFailure, result.Status);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Invalid_number_never_reaches_provider()
    {
        using var handler = new Stub((_, _) => throw new InvalidOperationException("Unexpected send."));
        using var http = new HttpClient(handler);
        var result = await new SmsIr(http, Options.Create(Settings)).SubmitAsync("02112345678", "text", default);
        Assert.Equal(SmsSubmission.InvalidRecipientOrText, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    private static string Success(string ids) => $$$"""{"status":1,"message":"ok","data":{"packId":"{{{Pack}}}","messageIds":[{{{ids}}}],"cost":2}}""";
    private static HttpResponseMessage Response(HttpStatusCode code, string json) => new(code) { Content = new StringContent(json) };

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return send(request, cancellationToken);
        }
    }
}
