using FluentValidation;
using Npgsql;

namespace RY.Api;

internal sealed class FoundationSettings
{
    public required string Postgres { get; init; }
    public required string[] Origins { get; init; }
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

        var origins = (config["Cors:Origins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (origins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(development && uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.GetLeftPart(UriPartial.Authority) != origin || uri.UserInfo.Length != 0 || origin.Contains('*')))
            throw new InvalidOperationException("Invalid Cors:Origins. Specify exact HTTPS origins or local development HTTP origins.");

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(config["BusinessTimeZone"] ?? "Asia/Tehran", out var zone))
            throw new InvalidOperationException("Invalid BusinessTimeZone.");
        if (!Enum.TryParse<LogLevel>(config["Logging:LogLevel:Default"] ?? "Information", true, out var level) || !Enum.IsDefined(level))
            throw new InvalidOperationException("Invalid Logging:LogLevel:Default.");
        return new()
        {
            Postgres = postgres, Origins = origins, BusinessZone = zone, Level = level,
            Diagnostics = development && config.GetValue("Diagnostics:Enabled", true)
        };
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
