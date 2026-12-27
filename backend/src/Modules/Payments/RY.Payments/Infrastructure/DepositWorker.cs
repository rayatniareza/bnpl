using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RY.Payments.Infrastructure;

internal sealed class DepositWorker(IServiceScopeFactory services, TimeProvider clock, IHostEnvironment env,
    IConfiguration config, ILogger<DepositWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("DevelopmentAuth:Enabled") || !config.GetValue("Payments:WorkerEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(4), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scan = services.CreateAsyncScope();
                foreach (var id in await scan.ServiceProvider.GetRequiredService<PspDeposits>().Scan(ct))
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<PspDeposits>().Process(id, ct);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        logger.LogError("Bank deposit for {ReceiptId} retained: {FailureType}", id, ex.GetType().Name);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError("PSP deposit scan unavailable: {FailureType}", ex.GetType().Name);
            }
        }
    }
}
