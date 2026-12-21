using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Audit.Contracts;
using RY.Ledger.Application.Reports;
using RY.Ledger.Contracts;

namespace RY.Ledger.Presentation.Reports;

internal static class ReportEndpoints
{
    private const string Read = "finance.reports.read";
    private const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    internal sealed record RebuildRequest(bool Confirm);

    internal static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/finance").WithTags("Finance").RequireAuthorization("Admin");
        group.MapGet("/dashboard", (IReportReader reports, CancellationToken ct) => reports.DashboardAsync(ct))
            .RequireAuthorization(Read);
        group.MapGet("/balances", Balance).RequireAuthorization(Read).Produces<FinancialBalance>();
        group.MapGet("/integrity", async (IReportReader reports, CancellationToken ct) =>
            Results.Text(System.Text.Json.JsonSerializer.Serialize(await reports.LatestAsync(ct),
                System.Text.Json.JsonSerializerOptions.Web), "application/json"))
            .RequireAuthorization("finance.integrity.read").Produces<IntegrityReport>();
        group.MapPost("/integrity/verify", (ILedgerIntegrityService service, CancellationToken ct) => service.VerifyAsync(ct))
            .RequireAuthorization("finance.integrity.read", "finance.integrity.execute");
        group.MapPost("/balances/rebuild", async (RebuildRequest request, IReportReader reports, CancellationToken ct) =>
            request.Confirm ? Results.Ok(await reports.RebuildAsync(ct)) : Problem("ledger.confirm_required"))
            .RequireAuthorization("finance.balances.rebuild", "finance.integrity.read", "finance.integrity.execute")
            .Produces<RebuildResult>();
        MapPage(group, "/journals", ReportKind.JournalList, "finance.journals.read");
        foreach (var (name, kind) in new[] { ("journals", ReportKind.Journals), ("general-ledger", ReportKind.GeneralLedger),
                     ("party-statement", ReportKind.PartyStatement), ("trial-balance", ReportKind.TrialBalance) })
        {
            MapPage(group, $"/reports/{name}", kind, Read);
            group.MapGet($"/reports/{name}/export", async ([AsParameters] ReportFilter filter, IReportReader reports,
                IAuditWriter audit, CancellationToken ct) =>
            {
                if (!filter.Valid(kind)) return Problem("ledger.report_filter");
                var data = await reports.ReadAsync(kind, filter, true, ct);
                if (data.Total > IReportReader.ExportLimit) return Problem("ledger.export_limit", 422);
                var bytes = ReportWorkbook.Write(kind, name, data, ct);
                await audit.WriteAsync("Ledger", "ReportExported", kind.ToString(),
                    filter.AccountId ?? filter.PartyId ?? Guid.NewGuid(), reasonCode: "ExcelExport");
                return Results.File(bytes, ExcelType, $"{name}.xlsx");
            }).RequireAuthorization(Read, "finance.reports.export").Produces(200, contentType: ExcelType);
        }
    }

    private static void MapPage(RouteGroupBuilder group, string route, ReportKind kind, string permission) =>
        group.MapGet(route, async ([AsParameters] ReportFilter filter, IReportReader reports, CancellationToken ct) =>
            filter.Valid(kind) ? Results.Ok(await reports.ReadAsync(kind, filter, false, ct)) : Problem("ledger.report_filter"))
            .RequireAuthorization(permission).Produces<ReportPage>();

    private static async Task<IResult> Balance(Guid? accountId, Guid? partyId, DateOnly? asOf,
        IFinancialBalanceQueryService balances, CancellationToken ct)
    {
        if (accountId is null && partyId is null) return Problem("ledger.balance_filter");
        var result = await balances.GetAsync(accountId, partyId, asOf, ct);
        return result is null ? Problem("ledger.balance_not_found", 404) : Results.Ok(result);
    }

    private static IResult Problem(string code, int status = 400) => Results.Problem(statusCode: status,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
