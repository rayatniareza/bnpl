using System.Net;
using FluentValidation;
using Npgsql;

namespace RY.Api;

internal sealed class FoundationSettings
{
    private static readonly (string App, string DefaultOrigin)[] BrowserDefaults =
    [
        ("Customer", "http://localhost:5173"), ("Merchant", "http://localhost:5174"),
        ("Gateway", "http://localhost:5175"), ("Admin", "http://localhost:5176")
    ];

    public required string Postgres { get; init; }
    public required string[] Origins { get; init; }
    public required IReadOnlyDictionary<string, string> BrowserOrigins { get; init; }
    public required string? SyntheticHttpAuthority { get; init; }
    public required bool RealSms { get; init; }
    public required IPAddress[] KnownProxies { get; init; }
    public required TimeZoneInfo BusinessZone { get; init; }
    public required bool Diagnostics { get; init; }
    public required LogLevel Level { get; init; }

    public static FoundationSettings Load(IConfiguration config, bool development)
    {
        var postgres = config.GetConnectionString("Postgres") ?? "";
        try
        {
            var db = new NpgsqlConnectionStringBuilder(postgres);
            if (string.IsNullOrWhiteSpace(db.Host) || string.IsNullOrWhiteSpace(db.Database) ||
                string.IsNullOrWhiteSpace(db.Username) || db.Port is < 1 or > 65535 ||
                db.IncludeErrorDetail || db.LogParameters || db.PersistSecurityInfo)
                throw new ArgumentException();
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidOperationException("Invalid ConnectionStrings:Postgres. Specify host, database and username; disable sensitive diagnostics.");
        }

        var syntheticHttp = config.GetValue<bool>("DevelopmentAuth:SyntheticHttpEnabled");
        var realSms = config["Sms:Provider"] == "SmsIr";
        if (realSms && syntheticHttp)
            throw new InvalidOperationException("SmsIr cannot be used with DevelopmentAuth:SyntheticHttpEnabled.");
        var knownProxies = new List<IPAddress>();
        foreach (var value in (config["ForwardedHeaders:KnownProxies"] ?? "")
                     .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryIpAddress(value, out var address))
                throw new InvalidOperationException("ForwardedHeaders:KnownProxies must contain only explicit proxy IP addresses.");
            knownProxies.Add(address);
        }
        if (realSms && (knownProxies.Count == 0 || config.GetValue<bool>("FORWARDEDHEADERS_ENABLED")))
            throw new InvalidOperationException("SmsIr requires ForwardedHeaders:KnownProxies and must not use ASPNETCORE_FORWARDEDHEADERS_ENABLED.");
        var configuredOrigin = config["DevelopmentAuth:SyntheticHttpOrigin"];
        if (!syntheticHttp && !string.IsNullOrEmpty(configuredOrigin))
            throw new InvalidOperationException("DevelopmentAuth:SyntheticHttpOrigin requires DevelopmentAuth:SyntheticHttpEnabled.");
        var syntheticOrigin = syntheticHttp ? configuredOrigin ?? "" : null;
        string? syntheticAuthority = null;
        if (syntheticOrigin is not null)
        {
            if (!development || !config.GetValue<bool>("DevelopmentAuth:Enabled"))
                throw new InvalidOperationException("DevelopmentAuth:SyntheticHttpOrigin requires Development and DevelopmentAuth:Enabled.");
            var uri = ExactOrigin(syntheticOrigin);
            if (uri is null || uri.Scheme != "http" || uri.HostNameType != UriHostNameType.IPv4 ||
                uri.IsLoopback || uri.Host == "0.0.0.0" || uri.Port == 0)
                throw new InvalidOperationException("Invalid DevelopmentAuth:SyntheticHttpOrigin. Specify a canonical non-loopback HTTP IPv4 origin.");
            syntheticAuthority = uri.Authority;
        }

        var origins = (config["Cors:Origins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (syntheticOrigin is not null)
        {
            if (origins.Length != 1 || origins[0] != syntheticOrigin)
                throw new InvalidOperationException("Cors:Origins must contain only DevelopmentAuth:SyntheticHttpOrigin in synthetic HTTP mode.");
        }
        else if (origins.Any(origin => !StandardOrigin(origin, development)))
            throw new InvalidOperationException("Invalid Cors:Origins. Specify exact HTTPS origins or local development HTTP origins.");
        if (realSms && origins.Any(origin => !StandardOrigin(origin, false)))
            throw new InvalidOperationException("SmsIr requires HTTPS Cors:Origins.");

        var browserOrigins = new Dictionary<string, string>();
        foreach (var (app, defaultOrigin) in BrowserDefaults)
        {
            var key = $"Browser:{app}Origin";
            var origin = config[key];
            if (realSms && (origin is null || !StandardOrigin(origin, false) || browserOrigins.ContainsValue(origin)))
                throw new InvalidOperationException("SmsIr requires explicit, distinct HTTPS Browser origins for all applications.");
            if (syntheticOrigin is not null ? origin != syntheticOrigin : origin is not null && !StandardOrigin(origin, development))
                throw new InvalidOperationException(syntheticOrigin is not null
                    ? $"{key} must exactly match DevelopmentAuth:SyntheticHttpOrigin in synthetic HTTP mode."
                    : $"Invalid {key}. Specify an exact HTTPS origin or a local development HTTP origin.");
            browserOrigins.Add(app, origin ?? defaultOrigin);
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(config["BusinessTimeZone"] ?? "Asia/Tehran", out var zone))
            throw new InvalidOperationException("Invalid BusinessTimeZone.");
        if (!Enum.TryParse<LogLevel>(config["Logging:LogLevel:Default"] ?? "Information", true, out var level) || !Enum.IsDefined(level))
            throw new InvalidOperationException("Invalid Logging:LogLevel:Default.");
        return new()
        {
            Postgres = postgres, Origins = origins, BrowserOrigins = browserOrigins, SyntheticHttpAuthority = syntheticAuthority,
            RealSms = realSms, KnownProxies = knownProxies.ToArray(),
            BusinessZone = zone, Level = level,
            Diagnostics = development && config.GetValue("Diagnostics:Enabled", true)
        };
    }

    private static Uri? ExactOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.GetLeftPart(UriPartial.Authority) == origin &&
        uri.UserInfo.Length == 0 && !origin.Contains('*') ? uri : null;

    private static bool StandardOrigin(string origin, bool development) => ExactOrigin(origin) is { } uri &&
        (uri.Scheme == "https" || (development && uri.Scheme == "http" && uri.IsLoopback));

    internal static IPAddress NormalizeIpAddress(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    internal static bool TryIpAddress(string value, out IPAddress address)
    {
        address = IPAddress.None;
        if (value.Contains('%') || !IPAddress.TryParse(value, out var parsed)) return false;
        address = NormalizeIpAddress(parsed);
        return !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any) && !address.Equals(IPAddress.None);
    }
}

internal sealed class BusinessClock(TimeProvider time, TimeZoneInfo zone)
{
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).Date);
}

internal sealed class ValidateRequest<T> : IEndpointFilter where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var validator = context.HttpContext.RequestServices.GetRequiredService<IValidator<T>>();
        await validator.ValidateAndThrowAsync(context.Arguments.OfType<T>().Single(), context.HttpContext.RequestAborted);
        return await next(context);
    }
}
