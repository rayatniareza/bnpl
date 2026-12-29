using System.Text.Json;
using Microsoft.Extensions.Configuration;
using RY.Api;
using RY.SharedKernel;

namespace RY.UnitTests;

public class FoundationTests
{
    private const string SyntheticOrigin = "http://192.168.1.190:8081";

    [Fact]
    public void Money_is_a_signed_value_in_rials()
    {
        var amount = new Money(21);
        Assert.Equal("IRR", amount.Currency);
        Assert.Equal(21, amount.AmountRial);
        Assert.Equal(new Money(21, "IRR"), amount);
        Assert.NotEqual(new Money(20), amount);
        Assert.Equal(new Money(22), amount + new Money(1));
        Assert.Equal(new Money(-1), amount - new Money(22));
        Assert.Throws<ArgumentException>(() => amount + new Money(1, "USD"));
        Assert.Throws<OverflowException>(() => amount + new Money(long.MaxValue));
        Assert.Throws<OverflowException>(() => new Money(long.MinValue) - amount);
    }

    [Fact]
    public void Conversion_never_rounds_or_truncates()
    {
        Assert.Equal(1.1m, new Money(11).ToToman());
        Assert.Equal(new Money(-15), Money.FromToman(-1.5m));
        Assert.Equal(new Money(long.MinValue), Money.FromToman(new Money(long.MinValue).ToToman()));
        Assert.Throws<ArgumentException>(() => Money.FromToman(0.01m));
        Assert.Throws<OverflowException>(() => Money.FromToman(long.MaxValue));
    }

    [Fact]
    public void Json_uses_integer_strings_even_beyond_javascript_safe_range()
    {
        var options = new JsonSerializerOptions { Converters = { new MoneyConverter() } };
        const string wire = """{"amountRial":"9223372036854775807","currency":"IRR"}""";
        var money = new Money(long.MaxValue);
        Assert.Equal(wire, JsonSerializer.Serialize(money, options));
        Assert.Equal(money, JsonSerializer.Deserialize<Money>(wire, options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>("""{"amountRial":1,"currency":"IRR"}""", options));
    }

    [Fact]
    public void Failures_do_not_have_values()
    {
        var success = Result<int>.Success(1);
        Assert.True(success.IsSuccess);
        Assert.Equal(1, success.Value);
        Assert.Null(success.Error);
        var failure = Result<int>.Failure(new(ErrorKind.Domain, "INVALID"));
        Assert.False(failure.IsSuccess);
        Assert.Equal("INVALID", failure.Error!.Code);
        Assert.Throws<InvalidOperationException>(() => failure.Value);
    }

    [Theory]
    [InlineData(ErrorKind.Validation, 400)]
    [InlineData(ErrorKind.Unauthorized, 401)]
    [InlineData(ErrorKind.Forbidden, 403)]
    [InlineData(ErrorKind.NotFound, 404)]
    [InlineData(ErrorKind.Conflict, 409)]
    [InlineData(ErrorKind.Domain, 422)]
    [InlineData(ErrorKind.Unavailable, 503)]
    [InlineData(ErrorKind.Unexpected, 500)]
    public void Error_status_is_stable(ErrorKind kind, int status) => Assert.Equal(status, ApiErrors.Status(kind));

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2025, 12, 31, 21, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public void Business_date_uses_tehran_by_default()
    {
        var settings = FoundationSettings.Load(Configuration(), false);
        Assert.Equal(new DateOnly(2026, 1, 1), new BusinessClock(new FixedTime(), settings.BusinessZone).Today);
        Assert.False(settings.Diagnostics);
    }

    private static IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:Postgres"] = "Host=localhost;Database=ry;Username=ry",
        ["Diagnostics:Enabled"] = "true"
    }).Build();

    [Theory]
    [InlineData("ConnectionStrings:Postgres", "")]
    [InlineData("ConnectionStrings:Postgres", "Host=localhost;Database=ry;Username=ry;Include Error Detail=true")]
    [InlineData("Cors:Origins", "*")]
    [InlineData("Cors:Origins", "http://localhost:5000")]
    [InlineData("Cors:Origins", "https://example.test/extra")]
    [InlineData("BusinessTimeZone", "Invalid/Zone")]
    [InlineData("Logging:LogLevel:Default", "bogus")]
    public void Production_rejects_bad_configuration(string key, string value)
    {
        var config = Configuration();
        config[key] = value;
        Assert.Throws<InvalidOperationException>(() => FoundationSettings.Load(config, false));
    }

    [Fact]
    public void Synthetic_http_requires_an_explicit_opt_in_and_keeps_normal_origins()
    {
        var config = Configuration();
        config["DevelopmentAuth:Enabled"] = "true";
        config["Cors:Origins"] = "http://localhost:5173,https://admin.example.test";
        config["Browser:AdminOrigin"] = "https://admin.example.test";
        var settings = FoundationSettings.Load(config, true);
        Assert.Null(settings.SyntheticHttpAuthority);
        Assert.Equal("http://localhost:5173", settings.BrowserOrigins["Customer"]);
        Assert.Equal("https://admin.example.test", settings.BrowserOrigins["Admin"]);

        config["Browser:GatewayOrigin"] = SyntheticOrigin;
        Assert.Throws<InvalidOperationException>(() => FoundationSettings.Load(config, true));
        config["Browser:GatewayOrigin"] = null;
        config["Cors:Origins"] = SyntheticOrigin;
        Assert.Throws<InvalidOperationException>(() => FoundationSettings.Load(config, true));
    }

    [Theory]
    [InlineData("http://192.168.1.190", "192.168.1.190")]
    [InlineData(SyntheticOrigin, "192.168.1.190:8081")]
    public void Synthetic_http_accepts_only_the_configured_origin(string origin, string authority)
    {
        var settings = FoundationSettings.Load(SyntheticConfiguration(origin), true);
        Assert.Equal(authority, settings.SyntheticHttpAuthority);
        Assert.Equal(origin, Assert.Single(settings.Origins));
        Assert.Equal(4, settings.BrowserOrigins.Count);
        Assert.All(settings.BrowserOrigins.Values, value => Assert.Equal(origin, value));
    }

    [Theory]
    [InlineData("DevelopmentAuth:SyntheticHttpEnabled", "false", true)]
    [InlineData("DevelopmentAuth:SyntheticHttpEnabled", null, true)]
    [InlineData("DevelopmentAuth:SyntheticHttpOrigin", null, true)]
    [InlineData("DevelopmentAuth:Enabled", "false", true)]
    [InlineData("DevelopmentAuth:Enabled", null, true)]
    [InlineData("DevelopmentAuth:Enabled", "true", false)]
    [InlineData("Browser:CustomerOrigin", null, true)]
    [InlineData("Browser:MerchantOrigin", "http://192.168.1.190", true)]
    [InlineData("Browser:GatewayOrigin", "http://192.168.1.190:8081/", true)]
    [InlineData("Browser:AdminOrigin", "https://192.168.1.190:8081", true)]
    [InlineData("Cors:Origins", "", true)]
    [InlineData("Cors:Origins", SyntheticOrigin + ",https://example.test", true)]
    public void Synthetic_http_rejects_incomplete_or_conflicting_configuration(string key, string? value, bool development)
    {
        var config = SyntheticConfiguration(SyntheticOrigin);
        config[key] = value;
        Assert.Throws<InvalidOperationException>(() => FoundationSettings.Load(config, development));
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://192.168.1.190")]
    [InlineData("http://127.0.0.2")]
    [InlineData("http://0.0.0.0")]
    [InlineData("http://localhost")]
    [InlineData("http://[::ffff:192.168.1.190]")]
    [InlineData("http://3232235966")]
    [InlineData("http://192.168.1.190:80")]
    [InlineData("http://192.168.1.190:0")]
    [InlineData("http://192.168.1.190/")]
    [InlineData("http://192.168.1.190?query")]
    [InlineData("http://192.168.1.190#fragment")]
    [InlineData("http://user@192.168.1.190")]
    public void Synthetic_http_rejects_noncanonical_origins(string origin) =>
        Assert.Throws<InvalidOperationException>(() => FoundationSettings.Load(SyntheticConfiguration(origin), true));

    private static IConfiguration SyntheticConfiguration(string origin)
    {
        var config = Configuration();
        config["DevelopmentAuth:Enabled"] = "true";
        config["DevelopmentAuth:SyntheticHttpEnabled"] = "true";
        config["DevelopmentAuth:SyntheticHttpOrigin"] = origin;
        config["Cors:Origins"] = origin;
        foreach (var app in new[] { "Customer", "Merchant", "Gateway", "Admin" })
            config[$"Browser:{app}Origin"] = origin;
        return config;
    }
}
