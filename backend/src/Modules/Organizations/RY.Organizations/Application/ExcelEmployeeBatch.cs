using System.Globalization;
using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal sealed class ExcelEmployeeBatch(IOrganizationsStore store, OrganizationService organizations, TimeProvider time) : IExcelEmployeeBatch
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

    public async Task EnsureOrganizationAsync(Guid organizationId, CancellationToken ct) => _ = await Find(organizationId, ct);

    public Task LockOrganizationAsync(Guid organizationId, CancellationToken ct) => store.LockOrganizationAsync(organizationId, ct);

    public async Task<ExcelRowReport[]> ValidateAsync(Guid organizationId, ExcelRawRow[] rows, Guid actorId, bool stage, CancellationToken ct)
    {
        var organization = await Find(organizationId, ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Tehran).DateTime);
        var candidates = rows.Select(Read).ToArray();
        var codes = candidates.Select(c => c.ProgramCode).OfType<string>().Distinct().ToArray();
        var programs = codes.Length == 0 ? [] : await store.ListAsync(store.Programs.Where(p =>
            p.OrganizationId == organizationId && codes.Contains(p.Terms.ProgramCode)), ct);
        var programsByCode = programs.ToDictionary(p => p.Terms.ProgramCode, StringComparer.Ordinal);
        var agreementIds = programs.Select(p => p.OrganizationContractId).Distinct().ToArray();
        var agreements = agreementIds.Length == 0 ? [] : await store.ListAsync(store.Agreements.Where(a =>
            a.OrganizationId == organizationId && agreementIds.Contains(a.Id)), ct);
        var agreementsById = agreements.ToDictionary(a => a.Id);
        var profiles = candidates.Select(c => c.Profile).OfType<EmployeeProfile>().ToArray();
        var numbers = profiles.Select(p => p.EmployeeNumber).Distinct().ToArray();
        var mobiles = profiles.Select(p => p.Mobile).Distinct().ToArray();
        var ids = profiles.Select(p => p.NationalId).OfType<string>().Distinct().ToArray();
        var current = store.Employees.Where(e => e.OrganizationId == organizationId && e.MembershipStatus != MembershipStatus.Terminated);
        var existing = profiles.Length == 0 ? [] : await store.ListAsync(current.Where(e => numbers.Contains(e.Profile.EmployeeNumber) ||
            mobiles.Contains(e.Profile.Mobile) || e.Profile.NationalId != null && ids.Contains(e.Profile.NationalId)), ct);

        MarkDuplicates(candidates, p => p.EmployeeNumber, existing.Select(e => e.Profile.EmployeeNumber), "employee_number");
        MarkDuplicates(candidates, p => p.Mobile, existing.Select(e => e.Profile.Mobile), "mobile");
        MarkDuplicates(candidates, p => p.NationalId, existing.Select(e => e.Profile.NationalId), "national_id");

        var assignments = new List<(Candidate Row, Guid AgreementId)>();
        foreach (var candidate in candidates)
        {
            if (organization.Status is OrganizationStatus.Suspended or OrganizationStatus.Rejected)
                candidate.Errors.Add(new("row", "excel.organization_inactive"));
            if (candidate.ProgramCode is null)
            {
                if (candidate.Profile?.ConfiguredCeilingRial is not null)
                    candidate.Errors.Add(new("program_code", "excel.program_required"));
                continue;
            }
            if (organization.Status != OrganizationStatus.Active || !programsByCode.TryGetValue(candidate.ProgramCode, out var program) ||
                program.Status != ProgramStatus.Active || !Dates.Contains(program.Terms.EffectiveFrom, program.Terms.EffectiveTo, today) ||
                !agreementsById.TryGetValue(program.OrganizationContractId, out var agreement) || !agreement.AppliesOn(today) ||
                !program.Terms.Compatible(agreement.Terms))
            {
                candidate.Errors.Add(new("program_code", "excel.program_unavailable"));
                continue;
            }
            if (candidate.Profile is not { } profile) continue;
            if (profile.ConfiguredCeilingRial > program.Terms.MaximumEmployeeCeilingRial)
                candidate.Errors.Add(new("configured_ceiling_rial", "excel.ceiling_exceeded"));
            candidate.Profile = profile with { ProgramId = program.Id };
            if (candidate.Errors.Count == 0) assignments.Add((candidate, agreement.Id));
        }

        if (assignments.Count != 0)
        {
            var targets = assignments.Select(a => a.AgreementId).Distinct().ToArray();
            var counts = await store.ListAsync(
                from employee in current
                join program in store.Programs.Where(p => p.OrganizationId == organizationId && targets.Contains(p.OrganizationContractId))
                    on employee.Profile.ProgramId equals (Guid?)program.Id
                group employee by program.OrganizationContractId into assigned
                select new { Id = assigned.Key, Count = assigned.Count() }, ct);
            var countsByAgreement = counts.ToDictionary(c => c.Id, c => c.Count);
            foreach (var group in assignments.GroupBy(a => a.AgreementId))
                if (group.Count() > agreementsById[group.Key].Terms.MaximumEmployees - countsByAgreement.GetValueOrDefault(group.Key))
                    foreach (var assignment in group) assignment.Row.Errors.Add(new("program_code", "excel.employee_capacity"));
        }

        var report = candidates.Select(c => new ExcelRowReport(c.Number, c.Profile?.EmployeeNumber, c.ProgramCode, c.Errors.ToArray())).ToArray();
        if (stage && report.All(r => r.Errors.Length == 0))
            await organizations.StageEmployeesAsync(organizationId, candidates.Select(c => c.Profile!).ToArray(), actorId, ct);
        return report;
    }

    private async Task<Organization> Find(Guid id, CancellationToken ct) =>
        await store.SingleAsync(store.Organizations.Where(o => o.Id == id), ct) ?? throw new ExcelImportException("excel.not_found", 404);

    private static Candidate Read(ExcelRawRow row)
    {
        var cells = row.Cells;
        var errors = new List<ExcelRowError>(row.Errors);
        var code = cells[7].Length <= 32 && !errors.Any(e => e.Column == "program_code")
            ? OrganizationValidation.Digits(OrganizationValidation.Text(cells[7], 32, "programCode") ?? "").ToUpperInvariant() : "";
        if (cells[7].Length > 32) errors.Add(new("program_code", "excel.invalid_value"));
        DateOnly? start = null;
        if (cells[9].Length != 0)
        {
            if (DateOnly.TryParseExact(OrganizationValidation.Digits(cells[9]), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) && date != default) start = date;
            else errors.Add(new("employment_start_date", "excel.invalid_date"));
        }
        var input = new EmployeeInput(cells[0], cells[1], cells[2], cells[3], cells[4], cells[5], cells[6], start, null, null, cells[8]);
        EmployeeProfile? profile = null;
        if (OrganizationValidation.TryEmployee(input, null, out var valid, out var field)) profile = valid;
        else errors.Add(new(field switch
        {
            "employeeNumber" => "employee_number", "firstName" => "first_name", "lastName" => "last_name", "nationalId" => "national_id",
            "configuredCeilingRial" => "configured_ceiling_rial", _ => field
        }, "excel.invalid_value"));
        return new(row.RowNumber, profile, code.Length == 0 ? null : code, errors);
    }

    private static void MarkDuplicates(Candidate[] rows, Func<EmployeeProfile, string?> key, IEnumerable<string?> existing, string column)
    {
        var live = existing.OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach (var group in rows.Where(row => row.Profile is not null).GroupBy(row => key(row.Profile!), StringComparer.Ordinal))
        {
            if (group.Key is null) continue;
            var duplicate = group.Skip(1).Any();
            var alreadyExists = live.Contains(group.Key);
            foreach (var row in group)
            {
                if (duplicate) row.Errors.Add(new(column, "excel.duplicate_row"));
                if (alreadyExists) row.Errors.Add(new(column, "excel.existing_membership"));
            }
        }
    }

    private sealed record Candidate(int Number, EmployeeProfile? Input, string? ProgramCode, List<ExcelRowError> Errors)
    {
        public EmployeeProfile? Profile { get; set; } = Input;
    }
}
