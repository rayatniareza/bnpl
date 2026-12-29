using System.IO.Compression;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using RY.Audit.Contracts;
using RY.Organizations.Application;
using RY.Organizations.Infrastructure;

namespace RY.UnitTests;

public sealed class OrganizationsExcelTests
{
    private static readonly ExcelImportLimits Limits = new(5 * 1024 * 1024, 5000, 20 * 1024 * 1024, 30);

    [Fact]
    public async Task Template_is_an_xlsx_and_an_edited_template_preserves_text_identifiers()
    {
        using var free = Book();
        await Reject(free, "excel.no_rows");
        using var edited = Book(Data(2));
        var row = Assert.Single(await new EmployeeWorkbook(Limits).ReadAsync(edited, default));
        Assert.Equal(2, row.RowNumber);
        Assert.Equal("0001", row.Cells[0]);
        Assert.Equal("09123456789", row.Cells[3]);
        Assert.Equal("0013546783", row.Cells[4]);
        Assert.Empty(row.Errors);
    }

    [Fact]
    public async Task Numeric_identifiers_fail_at_their_precise_rows()
    {
        using var stream = Book(new Row(new Cell { CellReference = "A4", CellValue = new CellValue("1234"), DataType = CellValues.Number })
            { RowIndex = 4 });
        var row = Assert.Single(await new EmployeeWorkbook(Limits).ReadAsync(stream, default));
        Assert.Equal(4, row.RowNumber);
        Assert.Equal(new ExcelRowError("employee_number", "excel.text_required"), Assert.Single(row.Errors));
    }

    [Fact]
    public async Task Rejects_formula_cells_and_external_relationships()
    {
        using var formula = Book(new Row(new Cell(new CellFormula("1+1"), new CellValue("2")) { CellReference = "A2" }) { RowIndex = 2 });
        await Reject(formula, "excel.formula_not_allowed");
        using var linked = Book(Data(2));
        using (var doc = SpreadsheetDocument.Open(linked, true))
            doc.WorkbookPart!.AddHyperlinkRelationship(new Uri("https://example.invalid/"), true);
        linked.Position = 0;
        await Reject(linked, "excel.external_link_not_allowed");
    }

    [Fact]
    public async Task Rejects_unsupported_parts_and_non_workbook_bytes()
    {
        using var fake = new MemoryStream("name,mobile"u8.ToArray());
        await Reject(fake, "excel.invalid_workbook");
        using var stream = Book(Data(2));
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, true))
            archive.CreateEntry("xl/vbaProject.bin");
        stream.Position = 0;
        await Reject(stream, "excel.unsupported_part");
    }

    [Fact]
    public async Task Enforces_compressed_expanded_and_data_row_limits()
    {
        using var stream = Book(Data(2), Data(3));
        await Reject(stream, "excel.file_too_large", Limits with { MaxBytes = 1 });
        stream.Position = 0;
        await Reject(stream, "excel.expanded_limit", Limits with { MaxExpandedBytes = 100 });
        stream.Position = 0;
        await Reject(stream, "excel.row_limit", Limits with { MaxRows = 1 });
    }

    [Fact]
    public void Result_keeps_formula_like_values_as_inline_strings()
    {
        var reports = new[] { new ExcelRowReport(2, "=1+1", "+cmd", []) };
        var batch = ExcelImportBatch.Create(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, 30, reports);
        batch.Confirm(DateTimeOffset.UtcNow);
        using var report = new MemoryStream(new EmployeeWorkbook(Limits).Result(batch.Report()));
        using var doc = SpreadsheetDocument.Open(report, false);
        var cells = doc.WorkbookPart!.WorksheetParts.SelectMany(p => p.Worksheet!.Descendants<Cell>()).ToArray();
        Assert.Equal(CellValues.InlineString, Assert.Single(cells, c => c.InnerText == "=1+1").DataType!.Value);
        Assert.DoesNotContain(cells, c => c.CellFormula is not null);
    }

    [Fact]
    public async Task Preview_is_scoped_and_confirmation_is_idempotent()
    {
        var backend = new Workflow();
        using var file = Book(Data(2));
        var org = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var preview = await backend.Service.PreviewAsync(org, actor, file, default);
        Assert.Equal("Preview", preview.Status);
        Assert.Equal(0, backend.Staged);
        Assert.Equal("excel.not_found", (await Assert.ThrowsAsync<ExcelImportException>(() =>
            backend.Service.ConfirmAsync(org, Guid.NewGuid(), preview.Id, default))).Code);
        Assert.Equal("excel.not_found", (await Assert.ThrowsAsync<ExcelImportException>(() =>
            backend.Service.ConfirmAsync(Guid.NewGuid(), actor, preview.Id, default))).Code);
        var confirmed = await backend.Service.ConfirmAsync(org, actor, preview.Id, default);
        var replay = await backend.Service.ConfirmAsync(org, actor, preview.Id, default);
        Assert.Equal("Confirmed", confirmed.Status);
        Assert.Equal(confirmed.ConfirmedAt, replay.ConfirmedAt);
        Assert.Equal(1, replay.ImportedRows);
        Assert.Equal(1, backend.Staged);
        Assert.Null(backend.Batch!.Payload);
        Assert.Equal(2, backend.Audits);
    }

    [Theory]
    [InlineData(true, "excel.invalid_rows")]
    [InlineData(false, "excel.preview_stale")]
    public async Task Invalid_or_stale_previews_never_stage_employees(bool invalidAtPreview, string code)
    {
        var backend = new Workflow { RejectRows = invalidAtPreview };
        using var file = Book(Data(2));
        var org = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var preview = await backend.Service.PreviewAsync(org, actor, file, default);
        Assert.Equal(invalidAtPreview ? 1 : 0, preview.InvalidRows);
        backend.RejectRows = true;
        Assert.Equal(code, (await Assert.ThrowsAsync<ExcelImportException>(() =>
            backend.Service.ConfirmAsync(org, actor, preview.Id, default))).Code);
        Assert.Equal(0, backend.Staged);
        Assert.Null(backend.Batch!.Payload);
    }

    private static async Task Reject(Stream stream, string code, ExcelImportLimits? limits = null) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<ExcelImportException>(() => new EmployeeWorkbook(limits ?? Limits)
            .ReadAsync(stream, default))).Code);

    private static MemoryStream Book(params Row[] rows)
    {
        var file = new MemoryStream();
        file.Write(new EmployeeWorkbook(Limits).Template());
        file.Position = 0;
        if (rows.Length > 0)
        {
            using var doc = SpreadsheetDocument.Open(file, true);
            var book = doc.WorkbookPart!;
            var sheet = book.Workbook!.Sheets!.Elements<Sheet>().Single(s => s.Name == "Employees");
            var data = ((WorksheetPart)book.GetPartById(sheet.Id!)).Worksheet!.GetFirstChild<SheetData>()!;
            data.Append(rows);
        }
        file.Position = 0;
        return file;
    }

    private static Row Data(uint rowNumber)
    {
        string[] values = ["0001", "Synthetic", "Employee", "09123456789", "0013546783", "", "", "DEMO", "5000000", "2026-01-15"];
        return new Row(values.Select((value, i) => new Cell(new InlineString(new Text(value)))
            { CellReference = $"{(char)('A' + i)}{rowNumber}", DataType = CellValues.InlineString })) { RowIndex = rowNumber };
    }

    private sealed class Workflow : IExcelImportStore, IExcelEmployeeBatch, IExcelPreviewProtection, IAuditWriter
    {
        public ExcelImportBatch? Batch { get; private set; }
        public int Staged { get; private set; }
        public int Audits { get; private set; }
        public bool RejectRows { get; set; }
        public ExcelImportService Service => new(this, this, new EmployeeWorkbook(Limits), this, this, TimeProvider.System, Limits);
        public void Add(ExcelImportBatch batch) => Batch = batch;
        public Task<ExcelImportBatch?> FindAsync(Guid org, Guid actor, Guid id, CancellationToken ct) =>
            Task.FromResult(Batch?.OrganizationId == org && Batch.ActorId == actor && Batch.Id == id ? Batch : null);
        public Task<OrganizationPage<ExcelImportSummary>> ListAsync(Guid org, Guid actor, int page, int pageSize, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task ClearExpiredPayloadsAsync(Guid org, Guid actor, DateTimeOffset now, CancellationToken ct) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
        public Task EnsureOrganizationAsync(Guid id, CancellationToken ct) => Task.CompletedTask;
        public Task LockOrganizationAsync(Guid id, CancellationToken ct) => Task.CompletedTask;
        public Task<ExcelRowReport[]> ValidateAsync(Guid org, ExcelRawRow[] rows, Guid actor, bool stage, CancellationToken ct)
        {
            if (stage && !RejectRows) Staged += rows.Length;
            return Task.FromResult(rows.Select(r => new ExcelRowReport(r.RowNumber, r.Cells[0], r.Cells[7],
                RejectRows ? [new ExcelRowError("mobile", "excel.existing_membership")] : [])).ToArray());
        }
        public byte[] Protect(ExcelImportBatch batch, ExcelRawRow[] rows) => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(rows);
        public ExcelRawRow[] Unprotect(ExcelImportBatch batch) => System.Text.Json.JsonSerializer.Deserialize<ExcelRawRow[]>(batch.Payload!)!;
        public Task WriteAsync(string module, string action, string targetType, Guid targetId, string outcome = "Success",
            string? reasonCode = null, Guid? actorId = null, CancellationToken ct = default)
        {
            Audits++;
            return Task.CompletedTask;
        }
    }
}
