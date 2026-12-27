using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Ledger.Application;
using RY.Ledger.Contracts;
using RY.Ledger.Infrastructure;
using RY.Ledger.Presentation;
using RY.Ledger.Reports;

namespace RY.Ledger;

public static class LedgerModule
{
    public const string Schema = "ledger";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<LedgerDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ILedgerStore>(sp => sp.GetRequiredService<LedgerDbContext>());
        services.AddHttpContextAccessor();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<LedgerEngine>(sp, postgres));
        services.AddScoped<IManualLedger>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddScoped<IFinancialPostingService>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddScoped<IOperatingCashGuard>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddScoped<IJournalReversalService>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddScoped<IFinancialPartyResolver>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddScoped<ILedgerAccountQueryService>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddScoped<IFinancialPeriodQueryService>(sp => sp.GetRequiredService<LedgerEngine>());
        services.AddLedgerReports(postgres);
    }

    public static void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapManualLedgerEndpoints();
        app.MapLedgerReports();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ILedgerStore>().InitializeAsync(token);
}
