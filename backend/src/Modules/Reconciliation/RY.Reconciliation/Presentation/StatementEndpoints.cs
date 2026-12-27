using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Reconciliation.Application;

namespace RY.Reconciliation.Presentation;

internal static class StatementEndpoints
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    internal static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/reconciliation").RequireAuthorization("Admin", "reconciliation.review").WithTags("Development reconciliation");
        group.AddEndpointFilter(async (context, next) =>
        {
            try { return await next(context); }
            catch (StatementError error) { return Results.Problem(statusCode: error.Status, extensions: new Dictionary<string, object?> { ["code"] = error.Message }); }
        });
        group.MapPost("/statements/preview", (StatementInput input, ClaimsPrincipal user, IStatements statements, CancellationToken ct) =>
            statements.Preview(Actor(user), input, ct));
        group.MapGet("/statements/template", (IStatementWorkbook workbook) => Results.File(workbook.Template(), Xlsx, "statement-template.xlsx"));
        group.MapPost("/statements/workbook/preview", async (string kind, HttpRequest request, IStatementWorkbook workbook,
            IStatements statements, CancellationToken ct) =>
        {
            if (!request.HasFormContentType || request.ContentLength is > 1_050_000)
                throw new StatementError("reconciliation.workbook_size_or_content");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("file") is not { Length: > 0 and <= 1_000_000 } file)
                throw new StatementError("reconciliation.workbook_size_or_content");
            await using var stream = file.OpenReadStream();
            var csv = await workbook.ReadCsv(stream, ct);
            return await statements.Preview(Actor(request.HttpContext.User), new(kind, csv), ct);
        }).Accepts<WorkbookForm>("multipart/form-data");
        group.MapPost("/statements/{id:guid}/confirm", (Guid id, ClaimsPrincipal user, IStatements statements, CancellationToken ct) =>
            statements.Confirm(Actor(user), id, ct));
        group.MapGet("/statements/{id:guid}", (Guid id, IStatements statements, CancellationToken ct) => statements.Read(id, ct));
        group.MapGet("/statements/{id:guid}/export", async (Guid id, IStatements statements, IStatementWorkbook workbook, CancellationToken ct) =>
            Results.File(workbook.Export(await statements.Read(id, ct)), Xlsx, "statement-discrepancies.xlsx"));
        group.MapGet("/unapplied", async (IStatements statements, CancellationToken ct) => new { EvidenceCount = await statements.Unapplied(ct) });
        group.MapGet("/controls", (IControlReport report, CancellationToken ct) => report.Get(ct));
        group.MapGet("/cases", (string? status, int? page, IStatements statements, CancellationToken ct) =>
            statements.Cases(status, page ?? 1, ct));
        group.MapPost("/statements/{id:guid}/rows/{rowNumber:int}/investigate", (Guid id, int rowNumber, StatementCaseInput input,
            ClaimsPrincipal user, IStatements statements, CancellationToken ct) =>
            statements.Investigate(Actor(user), id, rowNumber, input, ct)).RequireAuthorization("reconciliation.resolve");
        group.MapPost("/statements/{id:guid}/rows/{rowNumber:int}/resolve", (Guid id, int rowNumber, StatementCaseInput input,
            ClaimsPrincipal user, IStatements statements, CancellationToken ct) =>
            statements.Resolve(Actor(user), id, rowNumber, input, ct)).RequireAuthorization("reconciliation.resolve");
        group.MapGet("/statements/{id:guid}/rows/{rowNumber:int}/history", (Guid id, int rowNumber,
            IStatements statements, CancellationToken ct) => statements.CaseHistory(id, rowNumber, ct));
    }

    private sealed record WorkbookForm(IFormFile File);
}
