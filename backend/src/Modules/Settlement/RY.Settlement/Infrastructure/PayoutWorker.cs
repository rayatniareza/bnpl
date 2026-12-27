using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RY.Settlement.Infrastructure;

internal sealed class PayoutWorker(IServiceScopeFactory services, TimeProvider clock, IHostEnvironment env,
    IConfiguration config, ILogger<PayoutWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("DevelopmentAuth:Enabled") ||
            !config.GetValue("Settlement:WorkerEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(4), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scan = services.CreateAsyncScope();
                foreach (var id in await scan.ServiceProvider.GetRequiredService<Payouts>().Scan(stoppingToken))
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<Payouts>().Process(id, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError("Payout {PayoutId} retained: {FailureType}", id, ex.GetType().Name);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Payout scan unavailable: {FailureType}", ex.GetType().Name);
            }
        }
    }
}
