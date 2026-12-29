using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RY.Identity.Domain;

namespace RY.Identity.Infrastructure;

internal sealed class SmsSettings
{
    public string Provider { get; set; } = "Mock";
    public SmsIrSettings SmsIr { get; set; } = new();
    internal bool IsReal => Provider == "SmsIr";
    internal bool Valid => Provider == "Mock" || (IsReal && SmsIr.Valid);
}

internal sealed class SmsIrSettings
{
    public string ApiKey { get; set; } = "";
    public string LineNumber { get; set; } = "";
    internal long Sender => long.TryParse(LineNumber, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    internal bool Valid => Sender > 0 && ApiKey is { Length: > 0 and <= 256 } && ApiKey.All(c => c is >= '!' and <= '~');
}

internal static class OtpText
{
    internal static string Format(string code, int expirySeconds) => FormattableString.Invariant(
        $"کد ورود شما به رای: {code}\n\nاعتبار کد: {expirySeconds / 60} دقیقه\n\nاین کد را در اختیار دیگران قرار ندهید.");
}

internal enum SmsSubmission { Accepted, RecipientRestricted, InvalidRecipientOrText, InvalidKey, InvalidLine,
    InsufficientBalance, RateLimited, Rejected, HttpError, NetworkFailure, Timeout, Uncertain }

internal sealed record SmsResult(SmsSubmission Status, int? HttpStatus = null, int? AppStatus = null,
    Guid? PackId = null, int? MessageId = null);

internal sealed class SmsIr(HttpClient http, IOptions<SmsSettings> settings) : IDisposable
{
    internal const string ClientName = "SmsIrOtp";
    internal const string ApiKeyHeader = "X-API-KEY";

    public void Dispose() => http.Dispose();

    internal async Task<SmsResult> SubmitAsync(string canonicalMobile, string text, CancellationToken ct)
    {
        var recipient = IranianMobile.Normalize(canonicalMobile);
        if (recipient == null) return new(SmsSubmission.InvalidRecipientOrText);
        var options = settings.Value.SmsIr;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.sms.ir/v1/send/bulk");
        request.Headers.Add(ApiKeyHeader, options.ApiKey);
        request.Headers.Accept.ParseAdd("application/json");
        request.Content = JsonContent.Create(new
        {
            lineNumber = options.Sender, messageText = text, mobiles = new[] { "0" + recipient[3..] }, sendDateTime = (int?)null
        });
        int? status = null;
        try
        {
            // Buffer the small response within the client's timeout and size limit. No retry or redirect.
            using var response = await http.SendAsync(request, ct);
            status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.TooManyRequests) return new(SmsSubmission.RateLimited, status);
            if (status >= 500) return new(SmsSubmission.HttpError, status);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var code) ||
                code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var appCode))
                return Fallback();
            if (appCode != 1)
                return new(appCode switch
                {
                    10 or 11 or 12 => SmsSubmission.InvalidKey,
                    20 => SmsSubmission.RateLimited,
                    101 or 123 => SmsSubmission.InvalidLine,
                    102 => SmsSubmission.InsufficientBalance,
                    104 => SmsSubmission.InvalidRecipientOrText,
                    115 => SmsSubmission.RecipientRestricted,
                    0 => SmsSubmission.Uncertain,
                    _ => SmsSubmission.Rejected
                }, status, appCode);
            if (!response.IsSuccessStatusCode) return Fallback();
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
                !data.TryGetProperty("packId", out var pack) || pack.ValueKind != JsonValueKind.String ||
                !pack.TryGetGuid(out var packId) || packId == Guid.Empty ||
                !data.TryGetProperty("messageIds", out var ids) || ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() != 1)
                return new(SmsSubmission.Uncertain, status, appCode);
            var id = ids[0];
            if (id.ValueKind == JsonValueKind.Null) return new(SmsSubmission.InvalidRecipientOrText, status, appCode, packId);
            if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var acceptedId) || acceptedId < 0)
                return new(SmsSubmission.Uncertain, status, appCode, packId);
            return acceptedId == 0 ? new(SmsSubmission.RecipientRestricted, status, appCode, packId)
                : new(SmsSubmission.Accepted, status, appCode, packId, acceptedId);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(SmsSubmission.Timeout, status); }
        catch (HttpRequestException) { return new(SmsSubmission.NetworkFailure, status); }
        catch (JsonException) { return Fallback(); }

        SmsResult Fallback() => new(status switch
        {
            401 or 403 => SmsSubmission.InvalidKey,
            >= 200 and < 300 => SmsSubmission.Uncertain,
            _ => SmsSubmission.HttpError
        }, status);
    }
}
