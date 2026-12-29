using System.Security.Cryptography;
using System.Text;

namespace RY.Identity.Domain;

internal static class IranianMobile
{
    internal static string Digits(string text) => string.Concat(text.Select(c => c switch
    {
        >= '۰' and <= '۹' => (char)('0' + c - '۰'),
        >= '٠' and <= '٩' => (char)('0' + c - '٠'),
        _ => c
    }));

    internal static string? Normalize(string? text)
    {
        if (text is null or { Length: > 64 }) return null;
        var value = Digits(string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '-')));
        foreach (var prefix in new[] { "+98", "0098", "98" })
            if (value.StartsWith(prefix, StringComparison.Ordinal))
            {
                value = "0" + value[prefix.Length..];
                break;
            }
        return value.Length == 11 && value.StartsWith("09", StringComparison.Ordinal) && value.All(char.IsAsciiDigit)
            ? "+98" + value[1..] : null;
    }
}

internal sealed class Challenge
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Mobile { get; init; }
    public required string Source { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public int Attempts { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }
    public bool PendingSubmission { get; private set; }
    public required byte[] WrappedKey { get; init; }
    public byte[] Digest { get; private set; } = [];
    public string? Delivery { get; private set; }

    private byte[] Hash(string code, byte[] key) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{Id:N}:{Mobile}:{code}"));

    internal void Issue(string code, byte[] key, string? delivery)
    {
        Digest = Hash(code, key);
        Delivery = delivery;
    }

    internal void ReserveSubmission()
    {
        ClosedAt = CreatedAt;
        PendingSubmission = true;
    }

    internal void ActivateSubmission()
    {
        if (!PendingSubmission) throw new InvalidOperationException("OTP submission was not reserved.");
        ClosedAt = null;
        PendingSubmission = false;
    }

    internal void Close(DateTimeOffset now)
    {
        ClosedAt = now;
        PendingSubmission = false;
        Delivery = null;
    }

    internal string? Verify(string code, byte[] key, DateTimeOffset now, int limit)
    {
        if (ClosedAt != null) return "otp.invalid";
        if (ExpiresAt <= now) return "otp.expired";
        Attempts++;
        if (!CryptographicOperations.FixedTimeEquals(Digest, Hash(code, key)))
        {
            if (Attempts < limit) return "otp.invalid";
            Close(now);
            return "otp.rate_limited";
        }
        ConsumedAt = now;
        Close(now);
        return null;
    }
}

internal sealed class Session
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; init; }
    public required string Scheme { get; init; }
    public required string Device { get; init; }
    public required string IpAddress { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }

    internal bool Active(DateTimeOffset now, TimeSpan idle) =>
        RevokedAt == null && now < ExpiresAt && now - LastSeenAt < idle;
}
