using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RY.Risk.Application;
using RY.Risk.Contracts;
using RY.Risk.Domain;
using RY.Risk.Infrastructure;

namespace RY.Risk;

public static class RiskModule
{
    public static void MapEndpoints(IEndpointRouteBuilder app) => Presentation.RiskEndpoints.Map(app);
    public const string Schema = "risk";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<RiskDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddHttpContextAccessor();
        services.AddSingleton(sp =>
        {
            var env = sp.GetRequiredService<IHostEnvironment>();
            return new RiskRuntime(env.EnvironmentName, env.IsDevelopment());
        });
        services.AddScoped<IRiskStore>(_ => new PostgresRiskStore(postgres));
        services.AddScoped<IRiskCorrelation, HttpRiskCorrelation>();
        services.AddScoped<RiskCatalog>();
        services.AddScoped<IRiskPolicyQuery>(sp => sp.GetRequiredService<RiskCatalog>());
        services.AddScoped<IRiskEligibilityPreview>(sp => sp.GetRequiredService<RiskCatalog>());
        services.AddScoped<RiskAssessments>();
        services.AddScoped<IRiskAssessmentService>(sp => sp.GetRequiredService<RiskAssessments>());
    }

    public static async Task MigrateAsync(IServiceProvider scope, CancellationToken token)
    {
        await scope.GetRequiredService<RiskDbContext>().Database.MigrateAsync(token);
        if (scope.GetService<IHostEnvironment>()?.IsDevelopment() != true) return;
        var epoch = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var version = new RiskPolicyVersion(DevelopmentRiskReferences.DefaultPolicyVersionId, 1, "Active", epoch, null,
            RiskEngine.Defaults(), Guid.Empty, ApprovedAt: epoch);
        await scope.GetRequiredService<IRiskStore>().InsertAsync(new(new("8b6457ed-acb1-42b0-8d62-b65e29e5b000"),
            "RY-DEV-BASELINE", "سیاست پایه آزمایشی", "Development-only reference rules", "Active", 1, Guid.Empty,
            epoch, epoch, [version]), token);
    }

    private sealed class HttpRiskCorrelation(IHttpContextAccessor accessor) : IRiskCorrelation
    {
        public string? GetCorrelationId() => Guid.TryParse(accessor.HttpContext?.Response.Headers["X-Correlation-ID"].ToString(), out var id)
            ? id.ToString() : null;
    }
}
