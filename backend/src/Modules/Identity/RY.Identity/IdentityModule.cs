using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RY.Identity.Application;
using RY.Identity.Contracts;
using RY.Identity.Domain;
using RY.Identity.Infrastructure;
using RY.Identity.Presentation;

namespace RY.Identity;

public static class IdentityModule
{
    public const string Schema = "identity";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<IdentityDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<IIdentityStore>(sp => sp.GetRequiredService<IdentityDbContext>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddIdentityCore<Account>().AddRoles<Role>().AddEntityFrameworkStores<IdentityDbContext>().AddDefaultTokenProviders();
        services.AddOptions<IdentityOptions>().Configure<IConfiguration>((options, config) =>
        {
            options.Password.RequiredLength = 12;
            options.Password.RequiredUniqueChars = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            config.GetSection("Identity:Password").Bind(options.Password);
            config.GetSection("Identity:Lockout").Bind(options.Lockout);
        }).Validate(o => o.Password.RequiredLength is >= 12 and <= 256 && o.Lockout.MaxFailedAccessAttempts is > 0 and <= 20 &&
            o.Lockout.DefaultLockoutTimeSpan > TimeSpan.Zero, "Invalid Identity policy").ValidateOnStart();
        services.AddOptions<OtpSettings>().BindConfiguration("Identity:Otp").Validate(o => o.Valid).ValidateOnStart();
        services.AddOptions<SmsSettings>().BindConfiguration("Sms").Validate(o => o.Valid,
            "Set Sms:Provider to Mock or SmsIr. SmsIr requires a valid API key and positive numeric sender line.")
            .ValidateOnStart();
        services.AddOptions<OtpSettings>().Validate<IOptions<SmsSettings>>((o, sms) =>
            !sms.Value.IsReal || (o.ExpirySeconds % 60 == 0 && o.CooldownSeconds >= 10),
            "SmsIr OTP requires whole-minute expiry and a cooldown of at least 10 seconds.");
        services.AddHttpClient(SmsIr.ClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(8);
            http.MaxResponseContentBufferSize = 16 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        services.AddScoped(sp => new SmsIr(sp.GetRequiredService<IHttpClientFactory>().CreateClient(SmsIr.ClientName),
            sp.GetRequiredService<IOptions<SmsSettings>>()));
        services.AddOptions<SessionSettings>().BindConfiguration("Identity:Sessions").Validate(o => o.Valid).ValidateOnStart();
        services.AddScoped<DevelopmentInbox>();
        services.AddScoped<Sessions>();
        services.AddScoped<SessionEvents>();
        services.AddScoped<ICustomerAccess>(sp => sp.GetRequiredService<Sessions>());
        services.AddScoped<IStaffEligibility>(sp => sp.GetRequiredService<Sessions>());
        services.AddScoped<IMerchantAccess, MerchantAccess>();
        services.AddScoped<IAuthentication, Authentication>();
        services.AddScoped<Administration>();
        services.AddScoped<IAdministration>(sp => sp.GetRequiredService<Administration>());

        var authentication = services.AddAuthentication();
        foreach (var scheme in new[] { "Customer", "Admin", "Merchant" })
        {
            authentication.AddCookie(scheme);
            services.AddOptions<CookieAuthenticationOptions>(scheme).Configure<IHostEnvironment, TimeProvider, IOptions<SmsSettings>>((o, env, clock, sms) =>
            {
                var secure = !env.IsDevelopment() || sms.Value.IsReal;
                o.Cookie.Name = (secure ? "__Host-" : "") + "ry." + scheme.ToLowerInvariant();
                o.Cookie.Path = "/";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.SecurePolicy = secure ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                o.TimeProvider = clock;
                o.SlidingExpiration = false;
                o.EventsType = typeof(SessionEvents);
            });
        }
        services.AddAuthorization(options =>
        {
            options.AddPolicy("Customer", p => p.AddAuthenticationSchemes("Customer").RequireAuthenticatedUser().RequireClaim("ready", "Customer"));
            options.AddPolicy("AdminSession", p => p.AddAuthenticationSchemes("Admin").RequireAuthenticatedUser());
            options.AddPolicy("Admin", p => p.AddAuthenticationSchemes("Admin").RequireAuthenticatedUser().RequireClaim("ready", "Admin"));
            options.AddPolicy("MerchantSession", p => p.AddAuthenticationSchemes("Merchant").RequireAuthenticatedUser());
            options.AddPolicy("Merchant", p => p.AddAuthenticationSchemes("Merchant").RequireAuthenticatedUser().RequireClaim("ready", "Merchant"));
            foreach (var permission in Permissions.All)
                options.AddPolicy(permission, p => p.AddAuthenticationSchemes("Admin").RequireAuthenticatedUser()
                    .RequireClaim("ready", "Admin").RequireClaim("permission", permission));
        });
    }

    public static void MapEndpoints(IEndpointRouteBuilder app) => Endpoints.Map(app);

    public static Task<string?> ReadDevOtpAsync(IServiceProvider scope, Guid challengeId, CancellationToken ct = default) =>
        scope.GetRequiredService<DevelopmentInbox>().ReadAsync(challengeId, ct);

    public static async Task<Guid> CreateDevAdminAsync(IServiceProvider scope, string username, string password, CancellationToken ct = default)
    {
        scope.GetRequiredService<DevelopmentInbox>().RequireEnabled();
        using var transaction = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeOption.Required,
            new System.Transactions.TransactionOptions { IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted },
            System.Transactions.TransactionScopeAsyncFlowOption.Enabled);
        var id = await scope.GetRequiredService<Administration>().SeedAsync(username, password, ct);
        transaction.Complete();
        return id;
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<IIdentityStore>().InitializeAsync(token);
}
