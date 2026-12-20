using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using RY.Organizations.Application;

namespace RY.Organizations.Presentation;

internal static class ExcelImportEndpoints
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapEndpoints(IEndpointRouteBuilder app)
    {
        var imports = app.MapGroup("/api/v1/admin/organizations/{organizationId:guid}/imports").WithTags("Organizations")
            .RequireAuthorization("Admin", "organizations.read", "organizations.employees.import");
        imports.MapGet("", (Guid organizationId, HttpContext http, ExcelImportService service, int? page, int? pageSize, CancellationToken ct) =>
            Execute(http, async actor => Results.Ok(await service.ListAsync(organizationId, actor, page ?? 1, pageSize ?? 20, ct))));
        imports.MapGet("/template", (Guid organizationId, HttpContext http, ExcelImportService service, CancellationToken ct) =>
            Execute(http, async _ => Results.File(await service.TemplateAsync(organizationId, ct), Xlsx, "employee-import-template.xlsx")));
        imports.MapPost("/preview", (Guid organizationId, HttpContext http, ExcelImportService service, ExcelImportLimits limits, CancellationToken ct) =>
            Execute(http, async actor => Results.Ok(await Preview(http.Request, organizationId, actor, service, limits, ct))));
        imports.MapGet("/{importId:guid}", (Guid organizationId, Guid importId, HttpContext http, ExcelImportService service, CancellationToken ct) =>
            Execute(http, async actor => Results.Ok(await service.GetAsync(organizationId, actor, importId, ct))));
        imports.MapPost("/{importId:guid}/confirm", (Guid organizationId, Guid importId, HttpContext http, ExcelImportService service, CancellationToken ct) =>
            Execute(http, async actor => Results.Ok(await service.ConfirmAsync(organizationId, actor, importId, ct))));
        imports.MapGet("/{importId:guid}/result", (Guid organizationId, Guid importId, HttpContext http, ExcelImportService service, CancellationToken ct) =>
            Execute(http, async actor => Results.File(await service.ResultAsync(organizationId, actor, importId, ct), Xlsx, "employee-import-result.xlsx")));
    }

    private static async Task<IResult> Execute(HttpContext http, Func<Guid, Task<IResult>> handler)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || actor == Guid.Empty)
            return Results.Problem(statusCode: 403, extensions: new Dictionary<string, object?> { ["code"] = "ACCESS_DENIED" });
        try { return await handler(actor); }
        catch (ExcelImportException ex)
        {
            return Results.Problem(statusCode: ex.Status, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode is 400 or 413)
        {
            return Results.Problem(statusCode: ex.StatusCode, extensions: new Dictionary<string, object?>
                { ["code"] = ex.StatusCode == 413 ? "excel.file_too_large" : "excel.invalid_upload" });
        }
    }

    private static async Task<ExcelImportReport> Preview(HttpRequest request, Guid organizationId, Guid actor,
        ExcelImportService service, ExcelImportLimits limits, CancellationToken ct)
    {
        if (request.ContentLength > limits.MaxBytes + 16 * 1024)
            throw new ExcelImportException("excel.file_too_large", 413);
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var type) || type.MediaType != "multipart/form-data" ||
            HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 and <= 128 } boundary)
            throw new ExcelImportException("excel.invalid_upload", 415);
        var reader = new MultipartReader(boundary, request.Body) { HeadersCountLimit = 8, HeadersLengthLimit = 4096 };
        using var buffer = new MemoryStream();
        try
        {
            var section = await reader.ReadNextSectionAsync(ct);
            var file = section?.AsFileSection();
            if (file is null || file.Name != "file" || file.FileName.Length > 200 || file.FileName.Any(char.IsControl) ||
                file.FileName.IndexOfAny(['/', '\\', ':']) >= 0 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new ExcelImportException("excel.invalid_upload", 415);
            var chunk = new byte[16 * 1024];
            while (true)
            {
                var count = await section!.Body.ReadAsync(chunk, ct);
                if (count == 0) break;
                if (buffer.Length + count > limits.MaxBytes) throw new ExcelImportException("excel.file_too_large", 413);
                buffer.Write(chunk, 0, count);
            }
            if (await reader.ReadNextSectionAsync(ct) is not null) throw new ExcelImportException("excel.invalid_upload");
        }
        catch (BadHttpRequestException) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { throw new ExcelImportException("excel.invalid_upload"); }
        buffer.Position = 0;
        return await service.PreviewAsync(organizationId, actor, buffer, ct);
    }
}
