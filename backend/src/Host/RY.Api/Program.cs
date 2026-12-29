using System.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.HttpOverrides;
using RY.Identity;
using RY.Customers;
using RY.Audit;
using RY.Merchants;
using RY.Organizations;
using RY.Ledger;
using RY.Products;
using RY.Risk;
using RY.Credit;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;
using RY.Api;
using RY.Api.Endpoints;

var migrate = args.Contains("--migrate");
var command = args.FirstOrDefault() is "--create-dev-admin" or "--dev-otp";
var builder = WebApplication.CreateBuilder(command ? [] : args.Where(a => a != "--migrate").ToArray());
var development = builder.Environment.IsDevelopment();
var settings = FoundationSettings.Load(builder.Configuration, development);
builder.AddTelemetry(settings.Level);
builder.WebHost.ConfigureKestrel(server =>
{
    server.AddServerHeader = false;
    server.Limits.MaxRequestBodySize = 6 * 1024 * 1024;
});
var services = builder.Services;
services.AddHttpContextAccessor();
var protection = services.AddDataProtection().SetApplicationName("RY.BNPL");
if (development && builder.Configuration["DevelopmentAuth:KeyDirectory"] is { Length: > 0 } directory)
    protection.PersistKeysToFileSystem(new DirectoryInfo(directory));
services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.SuppressReadingTokenFromFormBody = true;
    options.Cookie.Name = "ry.csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = development && !settings.RealSms ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
services.AddSingleton(TimeProvider.System);
services.AddSingleton(settings.BusinessZone);
services.AddSingleton<BusinessClock>();
services.AddSingleton(_ => NpgsqlDataSource.Create(settings.Postgres));
services.AddHealthChecks().AddCheck<PostgresHealth>("postgres", timeout: TimeSpan.FromSeconds(4));
ModuleRegistry.Register(services, settings.Postgres);
services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new MoneyConverter()));
services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? ctx.HttpContext.TraceIdentifier);
services.AddCors(options => options.AddDefaultPolicy(policy => policy.WithOrigins(settings.Origins)
    .WithMethods("GET", "POST", "PUT", "DELETE").AllowCredentials()
    .WithHeaders("Content-Type", "X-Correlation-ID", "X-CSRF-TOKEN", "Idempotency-Key")
    .WithExposedHeaders("X-Correlation-ID", "Retry-After")));
services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.Identity?.IsAuthenticated == true && ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value is { } actor
                ? $"operator:{actor}:{HttpMethods.IsGet(ctx.Request.Method)}"
                : $"anonymous:{ctx.Connection.RemoteIpAddress}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1) }));
});
if (settings.Diagnostics)
{
    services.AddEndpointsApiExplorer();
    services.AddSwaggerGen(options =>
    {
        options.CustomSchemaIds(SchemaId);
        options.SwaggerDoc("v1", new()
        {
            Title = "RY BNPL", Version = "v1",
            Description = "Operational and development APIs. Separate customer, merchant and admin HttpOnly cookies. " +
                "Private requests require the matching application Origin. Before each mutation obtain the matching " +
                "auth/{context}/csrf token and send X-CSRF-TOKEN. Browser testing uses the application origins, not Swagger."
        });
    });
}

await using var app = builder.Build();
if (command)
{
    Environment.ExitCode = await DeveloperCommands.RunAsync(app, args);
    return;
}
if (migrate)
{
    await ModuleRegistry.MigrateAsync(app.Services, app.Environment, app.Lifetime.ApplicationStopping);
    return;
}
var forwardedClient = new object();
if (settings.KnownProxies.Length > 0)
{
    var forwarding = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1,
        RequireHeaderSymmetry = true
    };
    forwarding.KnownProxies.Clear();
    forwarding.KnownIPNetworks.Clear();
    foreach (var proxy in settings.KnownProxies) forwarding.KnownProxies.Add(proxy);
    if (settings.RealSms)
        app.Use(async (context, next) =>
        {
            // Record the immediate transport peer before forwarding rewrites it.
            var headers = context.Request.Headers;
            if (context.Connection.RemoteIpAddress is { } peer &&
                settings.KnownProxies.Contains(FoundationSettings.NormalizeIpAddress(peer)) &&
                headers["X-Forwarded-Proto"] == "https" && headers["X-Forwarded-For"] is { Count: 1 } client &&
                FoundationSettings.TryIpAddress(client.ToString(), out var address))
                context.Items[forwardedClient] = address;
            await next();
        });
    app.UseForwardedHeaders(forwarding);
}
if (!development) app.UseHsts();
app.UseRouting();
app.Use(Telemetry.Observe);
app.Use(ApiErrors.Handle);
app.UseStatusCodePages(ctx => ApiErrors.Problem(ctx.HttpContext.Response.StatusCode).ExecuteAsync(ctx.HttpContext));
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.CacheControl = "no-store";
    var probe = context.Request.Path == "/health/live" || context.Request.Path == "/health/ready";
    var trustedHttps = context.Request.IsHttps && context.Items.TryGetValue(forwardedClient, out var forwarded) &&
        context.Connection.RemoteIpAddress is { } remote && FoundationSettings.NormalizeIpAddress(remote).Equals(forwarded) &&
        !context.Request.Headers.ContainsKey("X-Forwarded-For") && !context.Request.Headers.ContainsKey("X-Forwarded-Proto");
    if ((settings.RealSms && !probe && !trustedHttps) || (!development && !context.Request.IsHttps))
    {
        await ApiErrors.Problem(400, "HTTPS_REQUIRED").ExecuteAsync(context);
        return;
    }
    // Leave internal health probes alone. Validate the public API authority before CORS,
    // including preflights. The edge owns app-prefix routing and cross-app destination rules.
    if (settings.SyntheticHttpAuthority is { } authority && context.Request.Path.StartsWithSegments("/api") &&
        (context.Request.Scheme != "http" || context.Request.Host.Value != authority))
    {
        await ApiErrors.Problem(400, "SYNTHETIC_HTTP_AUTHORITY_REQUIRED").ExecuteAsync(context);
        return;
    }
    await next();
});
app.UseCors();
app.Use((HttpContext context, RequestDelegate next) => BrowserSecurity.ExecuteAsync(context, next, settings));
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseAntiforgery();
if (settings.Diagnostics)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapSystem(settings.Diagnostics);
if (development && app.Configuration.GetValue<bool>("DevelopmentAuth:Enabled"))
{
    foreach (var scheme in new[] { "customer", "admin", "merchant" })
        app.MapGet($"/api/v1/auth/{scheme}/csrf", (HttpContext http, IAntiforgery antiforgery) =>
            new { token = antiforgery.GetAndStoreTokens(http).RequestToken })
            .AllowAnonymous().WithTags("Authentication").WithDescription("Acquire a request token for the current browser context.");
    IdentityModule.MapEndpoints(app);
    CustomersModule.MapEndpoints(app);
    AuditModule.MapEndpoints(app);
    MerchantsModule.MapEndpoints(app);
    OrganizationsModule.MapEndpoints(app);
    LedgerModule.MapEndpoints(app);
    ProductsModule.MapEndpoints(app);
    RiskModule.MapEndpoints(app);
    CreditModule.MapEndpoints(app);
    RY.Payments.PaymentsModule.MapEndpoints(app);
    RY.Orders.OrdersModule.MapEndpoints(app);
    RY.Lending.LendingModule.MapEndpoints(app);
    RY.Settlement.SettlementModule.MapEndpoints(app);
    RY.Treasury.TreasuryModule.MapEndpoints(app);
    RY.Reconciliation.ReconciliationModule.MapEndpoints(app);
    RY.Notifications.NotificationsModule.MapEndpoints(app);
    RY.Collections.CollectionsModule.MapEndpoints(app);
    RY.Crm.CrmModule.MapEndpoints(app);
}
await app.RunAsync();

static string SchemaId(Type type)
{
    if (type.IsArray) return SchemaId(type.GetElementType()!) + ".Array";
    var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
    var name = (definition.FullName ?? definition.Name).Replace('+', '.').Replace('`', '_');
    return type.IsGenericType ? name + "." + string.Join(".", type.GetGenericArguments().Select(SchemaId)) : name;
}

public partial class Program;
