using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RY.Api.Endpoints;

internal sealed record HealthResponse(string Status);
internal sealed record VersionResponse(string Version);
internal sealed record SystemInfo(string Product, string Version, string Environment, string Status, DateTimeOffset ServerTimeUtc);

internal static class SystemEndpoints
{
    private static readonly string Version = typeof(Program).Assembly.GetName().Version!.ToString(3);

    public static void MapSystem(this WebApplication app, bool diagnostics)
    {
        var system = app.MapGroup("/api/v1/system").WithTags("System");
        system.MapGet("/info", (TimeProvider clock, IHostEnvironment environment) =>
            new SystemInfo("RY BNPL", Version, environment.EnvironmentName, "Healthy", clock.GetUtcNow()))
            .WithDescription("Application metadata and UTC clock. Use readiness for dependency health.");
        system.MapGet("/version", () => new VersionResponse(Version)).WithDescription("API build version.");
        if (diagnostics)
            system.MapGet("/modules", () => ModuleRegistry.All).WithDescription("Development module registry.");

        var health = app.MapGroup("/health").WithTags("Health");
        health.MapGet("/live", () => new HealthResponse("Healthy")).WithDescription("Process liveness; no dependencies.");
        health.MapGet("/ready", async (HealthCheckService checks, CancellationToken token) =>
        {
            var report = await checks.CheckHealthAsync(token);
            return report.Status == HealthStatus.Healthy
                ? Results.Ok(new HealthResponse("Healthy"))
                : ApiErrors.Problem(new(SharedKernel.ErrorKind.Unavailable, "DEPENDENCY_UNAVAILABLE"));
        }).Produces<HealthResponse>().ProducesProblem(503).WithDescription("Checks PostgreSQL connectivity.");
    }
}
