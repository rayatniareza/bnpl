using RY.Audit.Contracts;

namespace RY.Organizations.Application;

internal sealed class ExcelImportService(IExcelImportStore store, IExcelEmployeeBatch employees, IEmployeeWorkbook workbook,
    IExcelPreviewProtection protection, IAuditWriter audit, TimeProvider time, ExcelImportLimits limits)
{
    public async Task<ExcelImportReport> PreviewAsync(Guid organizationId, Guid actorId, Stream file, CancellationToken ct)
    {
        await employees.EnsureOrganizationAsync(organizationId, ct);
        ExcelRawRow[] rows;
        try { rows = await workbook.ReadAsync(file, ct); }
        catch (ExcelImportException ex)
        {
            await audit.WriteAsync("Organizations", "EmployeeImportPreview", "Organization", organizationId,
                "Rejected", ex.Code, actorId);
            throw;
        }
        var now = time.GetUtcNow();
        var review = await employees.ValidateAsync(organizationId, rows, actorId, false, ct);
        var batch = ExcelImportBatch.Create(organizationId, actorId, now, limits.PreviewMinutes, review);
        if (batch.InvalidRows == 0) batch.ProtectPayload(protection.Protect(batch, rows));
        await store.ClearExpiredPayloadsAsync(organizationId, actorId, now, ct);
        store.Add(batch);
        await store.SaveAsync(ct);
        await audit.WriteAsync("Organizations", "EmployeeImportPreview", "EmployeeImport", batch.Id,
            batch.InvalidRows == 0 ? "Success" : "Rejected", batch.InvalidRows == 0 ? null : "excel.invalid_rows", actorId);
        return batch.Report();
    }

    public async Task<ExcelImportReport> ConfirmAsync(Guid organizationId, Guid actorId, Guid id, CancellationToken ct)
    {
        // Take the same organization lock as manual writes, then load the batch and re-check current data.
        // The private request transaction owns that lock through employee, batch and audit persistence.
        await employees.LockOrganizationAsync(organizationId, ct);
        var batch = await FindAsync(organizationId, actorId, id, ct);
        if (batch.ConfirmedAt.HasValue) return batch.Report();
        if (batch.InvalidRows != 0) throw new ExcelImportException("excel.invalid_rows", 409);
        if (batch.Payload is null) throw new ExcelImportException("excel.preview_expired", 410);
        var rows = protection.Unprotect(batch);
        var review = await employees.ValidateAsync(organizationId, rows, actorId, true, ct);
        if (review.Any(row => row.Errors.Length != 0))
        {
            batch.Reject(review);
            await store.SaveAsync(ct);
            await audit.WriteAsync("Organizations", "EmployeeImportConfirm", "EmployeeImport", id, "Rejected",
                "excel.preview_stale", actorId);
            throw new ExcelImportException("excel.preview_stale", 409);
        }
        batch.Confirm(time.GetUtcNow());
        await store.SaveAsync(ct);
        await audit.WriteAsync("Organizations", "EmployeeImportConfirm", "EmployeeImport", id, actorId: actorId);
        return batch.Report();
    }

    public async Task<byte[]> TemplateAsync(Guid organizationId, CancellationToken ct)
    {
        await employees.EnsureOrganizationAsync(organizationId, ct);
        return workbook.Template();
    }

    public async Task<byte[]> ResultAsync(Guid organizationId, Guid actorId, Guid id, CancellationToken ct)
    {
        var batch = await FindAsync(organizationId, actorId, id, ct);
        if (batch.ConfirmedAt is null) throw new ExcelImportException("excel.not_confirmed", 409);
        return workbook.Result(batch.Report());
    }

    public async Task<ExcelImportReport> GetAsync(Guid organizationId, Guid actorId, Guid id, CancellationToken ct) =>
        (await FindAsync(organizationId, actorId, id, ct)).Report();

    public async Task<OrganizationPage<ExcelImportSummary>> ListAsync(Guid organizationId, Guid actorId, int page,
        int pageSize, CancellationToken ct)
    {
        await employees.EnsureOrganizationAsync(organizationId, ct);
        if (page is < 1 or > 10000 || pageSize is < 1 or > 100) throw new ExcelImportException("excel.invalid_page");
        return await store.ListAsync(organizationId, actorId, page, pageSize, ct);
    }

    private async Task<ExcelImportBatch> FindAsync(Guid organizationId, Guid actorId, Guid id, CancellationToken ct)
    {
        var batch = await store.FindAsync(organizationId, actorId, id, ct) ?? throw new ExcelImportException("excel.not_found", 404);
        if (batch.ConfirmedAt is null && batch.ExpiresAt <= time.GetUtcNow())
            throw new ExcelImportException("excel.preview_expired", 410);
        return batch;
    }
}
