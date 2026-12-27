using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RY.Payments.Infrastructure;

internal sealed class PaymentResolutionWorker(IServiceScopeFactory services, TimeProvider clock, IHostEnvironment env,
    IConfiguration config, ILogger<PaymentResolutionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("DevelopmentAuth:Enabled") ||
            !config.GetValue("Payments:ResolutionWorkerEnabled", true)) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                var operations = scope.ServiceProvider.GetRequiredService<ManualPaymentResolution>();
                foreach (var id in await operations.Scan(stoppingToken))
                {
                    using var item = services.CreateScope();
                    try { await item.ServiceProvider.GetRequiredService<ManualPaymentResolution>().Apply(id, stoppingToken); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    { logger.LogError(ex, "Payment resolution worker failed for {ResolutionId}", id); }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogError(ex, "Payment resolution scan failed"); }
            await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
        }
    }
}
