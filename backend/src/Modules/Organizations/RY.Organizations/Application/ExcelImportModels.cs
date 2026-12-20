namespace RY.Organizations.Application;

internal sealed record ExcelImportLimits(int MaxBytes, int MaxRows, int MaxExpandedBytes, int PreviewMinutes);
internal sealed record ExcelRawRow(int RowNumber, string[] Cells, ExcelRowError[] Errors);
internal sealed record ExcelRowError(string Column, string Code);
internal sealed record ExcelRowReport(int RowNumber, string? EmployeeNumber, string? ProgramCode, ExcelRowError[] Errors);
internal sealed record ExcelImportReport(Guid Id, Guid OrganizationId, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, DateTimeOffset? ConfirmedAt, int TotalRows, int ValidRows, int InvalidRows,
    int ImportedRows, ExcelRowReport[] Rows);
internal sealed record ExcelImportSummary(Guid Id, Guid OrganizationId, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, DateTimeOffset? ConfirmedAt, int TotalRows, int ValidRows, int InvalidRows, int ImportedRows);

internal sealed class ExcelImportException(string code, int status = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

internal interface IEmployeeWorkbook
{
    Task<ExcelRawRow[]> ReadAsync(Stream input, CancellationToken ct);
    byte[] Template();
    byte[] Result(ExcelImportReport report);
}

internal interface IExcelEmployeeBatch
{
    Task EnsureOrganizationAsync(Guid organizationId, CancellationToken ct);
    Task LockOrganizationAsync(Guid organizationId, CancellationToken ct);
    // When staging, add employees to the current unit of work only if every row passes.
    Task<ExcelRowReport[]> ValidateAsync(Guid organizationId, ExcelRawRow[] rows, Guid actorId, bool stage, CancellationToken ct);
}

internal interface IExcelImportStore
{
    void Add(ExcelImportBatch batch);
    Task<ExcelImportBatch?> FindAsync(Guid organizationId, Guid actorId, Guid id, CancellationToken ct);
    Task<OrganizationPage<ExcelImportSummary>> ListAsync(Guid organizationId, Guid actorId, int page, int pageSize, CancellationToken ct);
    Task ClearExpiredPayloadsAsync(Guid organizationId, Guid actorId, DateTimeOffset now, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

internal interface IExcelPreviewProtection
{
    byte[] Protect(ExcelImportBatch batch, ExcelRawRow[] rows);
    ExcelRawRow[] Unprotect(ExcelImportBatch batch);
}

internal sealed class ExcelImportBatch
{
    public Guid Id { get; private init; }
    public Guid OrganizationId { get; private init; }
    public Guid ActorId { get; private init; }
    public DateTimeOffset CreatedAt { get; private init; }
    public DateTimeOffset ExpiresAt { get; private init; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public int TotalRows { get; private init; }
    public int InvalidRows { get; private set; }
    public string ReportJson { get; private set; } = "";
    public byte[]? Payload { get; private set; }

    public static ExcelImportBatch Create(Guid organizationId, Guid actorId, DateTimeOffset now, int duration,
        ExcelRowReport[] rows)
    {
        // PostgreSQL round-trips microseconds; use the same precision for the original and replay responses.
        now = new DateTimeOffset(now.UtcTicks - now.UtcTicks % 10, TimeSpan.Zero);
        var batch = new ExcelImportBatch { Id = Guid.NewGuid(), OrganizationId = organizationId, ActorId = actorId,
            CreatedAt = now, ExpiresAt = now.AddMinutes(duration), TotalRows = rows.Length };
        batch.SetReport(rows);
        return batch;
    }

    public void ProtectPayload(byte[] payload) => Payload = payload;

    public void Reject(ExcelRowReport[] rows)
    {
        SetReport(rows);
        Payload = null;
    }

    public void Confirm(DateTimeOffset now)
    {
        ConfirmedAt = new DateTimeOffset(now.UtcTicks - now.UtcTicks % 10, TimeSpan.Zero);
        Payload = null;
    }

    private void SetReport(ExcelRowReport[] rows)
    {
        InvalidRows = rows.Count(row => row.Errors.Length != 0);
        ReportJson = System.Text.Json.JsonSerializer.Serialize(rows);
    }

    public ExcelImportReport Report() => new(Id, OrganizationId, ConfirmedAt.HasValue ? "Confirmed" : "Preview", CreatedAt,
        ExpiresAt, ConfirmedAt, TotalRows, TotalRows - InvalidRows, InvalidRows, ConfirmedAt.HasValue ? TotalRows : 0,
        System.Text.Json.JsonSerializer.Deserialize<ExcelRowReport[]>(ReportJson)!);
}
