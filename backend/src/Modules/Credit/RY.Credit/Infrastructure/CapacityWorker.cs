using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RY.Credit.Contracts;

namespace RY.Credit.Infrastructure;

internal sealed class CreditExpiryWorker(IServiceScopeFactory scopes, IConfiguration settings, IHostEnvironment environment,
    TimeProvider clock, ILogger<CreditExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!environment.IsDevelopment() || !settings.GetValue("Credit:ExpiryWorkerEnabled", true)) return;
        var seconds = Math.Clamp(settings.GetValue("Credit:ExpiryIntervalSeconds", 60), 1, 3600);
        var batch = Math.Clamp(settings.GetValue("Credit:ExpiryBatchSize", 100), 1, 1000);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ICreditReservationService>().ExpireAsync(batch, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Credit expiry batch failed ({ErrorType}); the next interval retries overdue reservations", ex.GetType().Name); }
        }
    }
}

internal sealed class UnavailableCreditEvidence : ICreditPaymentVerification, ICreditRestorationVerification
{
    public Task<CreditPaymentOutcome?> VerifyAsync(CaptureCredit command, long immediatePaymentRial, CancellationToken ct) =>
        Task.FromResult<CreditPaymentOutcome?>(null);

    public Task<bool> VerifyAsync(RestoreCredit command, bool isDrawReversal, CancellationToken ct) => Task.FromResult(false);
}
