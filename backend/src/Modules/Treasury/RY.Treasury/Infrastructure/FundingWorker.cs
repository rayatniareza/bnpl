using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RY.Treasury.Infrastructure;

internal sealed class FundingWorker(IServiceScopeFactory services, TimeProvider clock, IHostEnvironment env,
    IConfiguration config, ILogger<FundingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("DevelopmentAuth:Enabled") || !config.GetValue("Treasury:WorkerEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(4), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scan = services.CreateAsyncScope();
                foreach (var id in await scan.ServiceProvider.GetRequiredService<TreasuryOperations>().Scan(ct))
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<TreasuryOperations>().Process(id, ct);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        logger.LogError("Funding transfer {TransferId} retained: {FailureType}", id, ex.GetType().Name);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError("Funding scan unavailable: {FailureType}", ex.GetType().Name);
            }
        }
    }
}
