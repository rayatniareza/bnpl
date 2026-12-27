using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Payments.Contracts;
using RY.Reconciliation.Application;
using RY.Reconciliation.Domain;

namespace RY.Reconciliation.Infrastructure;

internal sealed class Statements(ReconciliationDbContext db, IPaymentReconciliation payments, IAuditWriter audit, TimeProvider clock,
    IHostEnvironment environment) : IStatements
{
    private void RequireTransaction()
    {
        if (!environment.IsDevelopment() || Transaction.Current is null) throw new StatementError("reconciliation.unavailable", 403);
    }

    private static StatementLine[] Parse(StatementInput input)
    {
        if (input.Kind is not ("PSP" or "Bank") || input.Csv is not { Length: > 0 and <= 200_000 })
            throw new StatementError("reconciliation.invalid_statement");
        var lines = input.Csv.Split('\n');
        var header = lines[0].TrimEnd('\r');
        var hasCurrency = header == "ExternalReference,AmountRial,Currency";
        if (header != "ExternalReference,AmountRial" && !hasCurrency || lines.Length > 2002)
            throw new StatementError("reconciliation.invalid_columns_or_size");
        var output = new List<StatementLine>();
        for (var index = 1; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (index == lines.Length - 1 && line.Length == 0) break;
            var columns = line.Split(',');
            if (columns.Length != (hasCurrency ? 3 : 2) || columns[0] is not { Length: > 0 and <= 120 } reference || !char.IsAsciiLetterOrDigit(reference[0]) ||
                reference.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) ||
                !long.TryParse(columns[1], NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                throw new StatementError($"reconciliation.invalid_row_{index + 1}");
            if (hasCurrency && columns[2] != "IRR") throw new StatementError("reconciliation.currency_unsupported");
            output.Add(new(reference, amount.ToString(CultureInfo.InvariantCulture), "IRR"));
        }
        if (output.Count is < 1 or > 2000) throw new StatementError("reconciliation.invalid_size");
        return output.ToArray();
    }

    private async Task<StatementMatch[]> Match(Statement statement, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<StatementLine[]>(statement.LinesJson)!;
        var repeats = rows.GroupBy(x => x.Reference).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var receipts = (await payments.MatchAsync(rows.Select(x => x.Reference).Distinct().ToArray(), ct))
            .Where(x => statement.Kind == "Bank" ? x.Purpose is PaymentPurpose.PspDeposit or PaymentPurpose.FundingReceipt or PaymentPurpose.FundingRepayment or PaymentPurpose.MerchantPayout
                : x.Purpose is PaymentPurpose.PurchaseInitialPayment or PaymentPurpose.InstallmentRepayment or PaymentPurpose.PartialRepayment or PaymentPurpose.EarlySettlement or PaymentPurpose.CustomerRefund)
            .ToDictionary(x => x.Reference, StringComparer.Ordinal);
        return rows.Select((row, index) =>
        {
            receipts.TryGetValue(row.Reference, out var receipt);
            var verified = receipt?.AmountRial.ToString(CultureInfo.InvariantCulture);
            return new StatementMatch(index + 1, row.Reference, row.AmountRial, row.Currency, repeats.Contains(row.Reference) ? "Duplicate" : receipt is null ? "MissingProviderRecord" :
                verified != row.AmountRial ? "AmountMismatch" : !receipt.Applied ? "PendingInvestigation" : "Matched", verified);
        }).ToArray();
    }

    public async Task<StatementView> Preview(Guid actor, StatementInput input, CancellationToken ct)
    {
        RequireTransaction();
        var rows = Parse(input);
        var json = JsonSerializer.Serialize(rows);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({"ry.statement:" + input.Kind + ":" + hash},0))", ct);
        var row = await db.Set<Statement>().SingleOrDefaultAsync(x => x.Kind == input.Kind && x.Digest == hash, ct);
        if (row is not null)
        {
            if (row.CreatedBy != actor) throw new StatementError("reconciliation.already_imported", 409);
            return await Describe(row, ct);
        }
        row = new Statement { CreatedBy = actor, CreatedAtUtc = clock.GetUtcNow(), Kind = input.Kind, Digest = hash, LinesJson = json };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        return await Describe(row, ct);
    }

    public async Task<StatementView> Confirm(Guid actor, Guid id, CancellationToken ct)
    {
        RequireTransaction();
        var row = await db.Set<Statement>().FromSqlInterpolated($"select * from reconciliation.statements where id={id} for update")
            .SingleOrDefaultAsync(ct) ?? throw new StatementError("reconciliation.not_found", 404);
        if (row.CreatedBy != actor) throw new StatementError("reconciliation.not_found", 404);
        if (!row.ConfirmedAtUtc.HasValue)
        {
            row.ResultJson = JsonSerializer.Serialize(await Match(row, ct));
            row.ConfirmedAtUtc = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync("Reconciliation", "StatementConfirmed", "Statement", id, actorId: actor);
        }
        return await Describe(row, ct);
    }

    public async Task<StatementView> Read(Guid id, CancellationToken ct) => await Describe(
        await db.Set<Statement>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.ConfirmedAtUtc != null, ct) ??
            throw new StatementError("reconciliation.not_found", 404), ct);

    private async Task<StatementView> Describe(Statement row, CancellationToken ct)
    {
        var matches = row.ResultJson is { } result ? ReadConfirmedMatches(result) : await Match(row, ct);
        var cases = await db.Set<StatementCase>().AsNoTracking().Where(x => x.StatementId == row.Id).ToDictionaryAsync(x => x.RowNumber, ct);
        return new(row.Id, row.Kind, row.ConfirmedAtUtc.HasValue, matches.Select(match =>
            cases.TryGetValue(match.RowNumber, out var issue) ? match with { Case = View(issue) } : match).ToArray());
    }

    private static StatementCaseView View(StatementCase issue) => new(issue.Id, issue.StatementId, issue.RowNumber, issue.Reference, issue.Status,
        issue.InvestigatorId, issue.InvestigationReason, issue.InvestigationNote, issue.InvestigatedAtUtc, issue.ResolverId,
        issue.ResolutionCode, issue.ResolutionNote, issue.ResolvedAtUtc);

    public async Task<StatementCaseView[]> Cases(string? status, int page, CancellationToken ct)
    {
        if (page is < 1 or > 100_000 || status is not (null or "Investigating" or "Resolved"))
            throw new StatementError("reconciliation.case_filter", 400);
        var query = db.Set<StatementCase>().AsNoTracking();
        if (status is not null) query = query.Where(x => x.Status == status);
        return (await query.OrderBy(x => x.Status).ThenBy(x => x.InvestigatedAtUtc).ThenBy(x => x.Id)
            .Skip((page - 1) * 100).Take(100).ToArrayAsync(ct)).Select(View).ToArray();
    }

    public async Task<StatementCaseView> Investigate(Guid actor, Guid id, int rowNumber, StatementCaseInput input, CancellationToken ct)
    {
        RequireTransaction();
        ValidateCase(actor, rowNumber, input);
        var statement = await LockedStatement(id, ct);
        var match = ConfirmedRow(statement, rowNumber);
        if (match.Status == "Matched") throw new StatementError("reconciliation.row_has_no_discrepancy", 409);
        if (await db.Set<StatementCase>().SingleOrDefaultAsync(x => x.StatementId == id && x.RowNumber == rowNumber, ct) is { } existing)
            return existing.Status == "Investigating" && existing.InvestigatorId == actor && existing.InvestigationReason == input.ReasonCode && existing.InvestigationNote == input.Note
                ? View(existing) : throw new StatementError("reconciliation.case_already_exists", 409);
        var now = clock.GetUtcNow();
        var issue = new StatementCase { StatementId = id, RowNumber = rowNumber, Reference = match.Reference,
            Status = "Investigating", InvestigatorId = actor, InvestigationReason = input.ReasonCode,
            InvestigationNote = input.Note, InvestigatedAtUtc = now };
        db.Add(issue);
        db.Add(new StatementCaseAction { CaseId = issue.Id, Action = "InvestigationStarted", ActorId = actor,
            ReasonCode = input.ReasonCode, Note = input.Note, AtUtc = now });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Reconciliation", "DiscrepancyInvestigationStarted", "StatementCase", issue.Id, actorId: actor, reasonCode: input.ReasonCode);
        return View(issue);
    }

    public async Task<StatementCaseView> Resolve(Guid actor, Guid id, int rowNumber, StatementCaseInput input, CancellationToken ct)
    {
        RequireTransaction();
        ValidateCase(actor, rowNumber, input);
        _ = await LockedStatement(id, ct);
        var issue = await db.Set<StatementCase>().FromSqlInterpolated($"select * from reconciliation.statement_cases where statement_id={id} and row_number={rowNumber} for update")
            .SingleOrDefaultAsync(ct) ?? throw new StatementError("reconciliation.case_not_found", 404);
        if (issue.Status == "Resolved")
            return issue.ResolverId == actor && issue.ResolutionCode == input.ReasonCode && issue.ResolutionNote == input.Note
                ? View(issue) : throw new StatementError("reconciliation.case_resolved", 409);
        if (issue.Status != "Investigating") throw new StatementError("reconciliation.case_state", 409);
        var now = clock.GetUtcNow();
        issue.Status = "Resolved";
        issue.ResolverId = actor;
        issue.ResolutionCode = input.ReasonCode;
        issue.ResolutionNote = input.Note;
        issue.ResolvedAtUtc = now;
        db.Add(new StatementCaseAction { CaseId = issue.Id, Action = "DiscrepancyResolved", ActorId = actor,
            ReasonCode = input.ReasonCode, Note = input.Note, AtUtc = now });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Reconciliation", "DiscrepancyResolved", "StatementCase", issue.Id, actorId: actor, reasonCode: input.ReasonCode);
        return View(issue);
    }

    public async Task<StatementCaseHistoryView[]> CaseHistory(Guid id, int rowNumber, CancellationToken ct)
    {
        if (rowNumber is < 1 or > 2000) throw new StatementError("reconciliation.row_number", 400);
        var issueId = await db.Set<StatementCase>().Where(x => x.StatementId == id && x.RowNumber == rowNumber)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct) ?? throw new StatementError("reconciliation.case_not_found", 404);
        return (await db.Set<StatementCaseAction>().AsNoTracking().Where(x => x.CaseId == issueId)
            .OrderBy(x => x.AtUtc).ThenBy(x => x.Id).ToArrayAsync(ct))
            .Select(x => new StatementCaseHistoryView(x.Action, x.ActorId, x.ReasonCode, x.Note, x.AtUtc)).ToArray();
    }

    private static void ValidateCase(Guid actor, int rowNumber, StatementCaseInput input)
    {
        if (actor == Guid.Empty || rowNumber is < 1 or > 2000 || input.ReasonCode is not { Length: > 0 and <= 80 } ||
            input.ReasonCode.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')) ||
            input.Note is { Length: > 500 } || input.Note?.Any(char.IsControl) == true)
            throw new StatementError("reconciliation.case_invalid", 400);
    }

    private async Task<Statement> LockedStatement(Guid id, CancellationToken ct) => await db.Set<Statement>()
        .FromSqlInterpolated($"select * from reconciliation.statements where id={id} for update")
        .SingleOrDefaultAsync(ct) ?? throw new StatementError("reconciliation.not_found", 404);

    // Older confirmed results preserve original row order but do not store row numbers or currency.
    // Derive the missing metadata on read without changing the historical match decision.
    internal static StatementMatch[] ReadConfirmedMatches(string result) => JsonSerializer.Deserialize<StatementMatch[]>(result)!
        .Select((match, index) => match with { RowNumber = index + 1, Currency = match.Currency ?? "IRR" }).ToArray();

    private static StatementMatch ConfirmedRow(Statement statement, int rowNumber)
    {
        if (statement.ConfirmedAtUtc is null || statement.ResultJson is null) throw new StatementError("reconciliation.not_confirmed", 409);
        var rows = ReadConfirmedMatches(statement.ResultJson);
        return rows.SingleOrDefault(x => x.RowNumber == rowNumber) ?? throw new StatementError("reconciliation.row_not_found", 404);
    }

    public Task<long> Unapplied(CancellationToken ct) => payments.CountUnappliedAsync(ct);
}
