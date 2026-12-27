using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RY.Credit.Contracts;
using RY.Ledger.Contracts;

namespace RY.Lending.Infrastructure;

internal sealed class RepaymentWorker(IServiceScopeFactory services, TimeProvider clock, IHostEnvironment env,
    IConfiguration config, ILogger<RepaymentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("DevelopmentAuth:Enabled") ||
            !config.GetValue("Lending:WorkerEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scan = services.CreateAsyncScope();
                var ids = await scan.ServiceProvider.GetRequiredService<Repayments>().Scan(stoppingToken);
                foreach (var id in ids)
                {
                    try
                    {
                        await using var scope = services.CreateAsyncScope();
                        await Apply(scope.ServiceProvider, id, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError("Repayment {RepaymentId} retained: {FailureType}", id, ex.GetType().Name);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Repayment scan unavailable: {FailureType}", ex.GetType().Name);
            }
        }
    }

    internal static Task Apply(IServiceProvider scope, Guid id, CancellationToken ct) => scope.GetRequiredService<Repayments>()
        .Apply(id, scope.GetRequiredService<ICreditRestorationService>(), scope.GetRequiredService<IFinancialPostingService>(),
            scope.GetRequiredService<ILedgerAccountQueryService>(), scope.GetRequiredService<IFinancialPartyResolver>(), ct);
}
