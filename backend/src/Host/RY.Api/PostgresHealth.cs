using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace RY.Api;

internal sealed class PostgresHealth(NpgsqlDataSource data, ILogger<PostgresHealth> log) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = data.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken);
            Telemetry.Readiness.Record(1);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            log.LogWarning("PostgreSQL readiness failed ({FailureKind})", ex.GetType().Name);
            Telemetry.Readiness.Record(0);
            return HealthCheckResult.Unhealthy();
        }
    }
}
