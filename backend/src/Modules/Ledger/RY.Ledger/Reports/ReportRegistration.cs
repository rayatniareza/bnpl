using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Audit.Contracts;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;
using RY.Ledger.Infrastructure.Reports;
using RY.Ledger.Presentation.Reports;

namespace RY.Ledger.Reports;

internal static class ReportRegistration
{
    internal static void AddLedgerReports(this IServiceCollection services, string postgres)
    {
        services.AddScoped(sp => new ReportStore(postgres, sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IAuditWriter>()));
        services.AddScoped<IReportReader>(sp => sp.GetRequiredService<ReportStore>());
        services.AddScoped<IFinancialBalanceQueryService>(sp => sp.GetRequiredService<ReportStore>());
        services.AddScoped<ILedgerIntegrityService>(sp => sp.GetRequiredService<ReportStore>());
    }

    internal static void MapLedgerReports(this IEndpointRouteBuilder app) => ReportEndpoints.Map(app);
}
