using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using RY.Ledger.Contracts;
using RY.Ledger.Domain;

namespace RY.Ledger.Application;

internal static class PostingRules
{
    internal static string Fingerprint<T>(T content) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));

    internal static JournalEntry Entry(this JournalInput draft)
    {
        if (draft.JournalType is not ("Standard" or "Adjustment" or "OpeningBalance"))
            throw new LedgerException("ledger.journal_type");
        if (draft.Lines is null || draft.Lines.Any(l => l == null)) throw new LedgerException("ledger.lines");
        return new(draft.Lines.Select(l => new JournalLine(l.AccountId, l.PartyId, l.Direction,
            JournalLine.Parse(l.AmountRial, l.Currency), l.Description, l.BusinessReferenceType, l.BusinessReferenceId)),
            draft.Currency, draft: true);
    }

    internal static JournalEntry Entry(this JournalView journal, bool draft = false) =>
        new(journal.Lines.Select(l => new JournalLine(l.AccountId, l.PartyId, l.Direction,
            JournalLine.Parse(l.AmountRial, l.Currency), l.Description, l.BusinessReferenceType, l.BusinessReferenceId)),
            journal.Currency, draft);

    internal static void Transition(this JournalView journal, string next, Operator actor, int? version)
    {
        if (journal.SourceModule != "Backoffice") throw new LedgerException("ledger.invalid_state", 409);
        if (journal.Version != version) throw new LedgerException("ledger.version", 409);
        JournalEntry.CheckTransition(journal.Status, next, journal.CreatedBy, actor.Id);
        if (journal.SubmittedBy == actor.Id) throw new LedgerException("ledger.maker_checker", 403);
    }

    internal static PostingResult Result(this JournalView journal) => new(journal.Id, journal.JournalNumber,
        journal.PostedAt!.Value, journal.AccountingDate, long.Parse(journal.DebitRial, CultureInfo.InvariantCulture),
        long.Parse(journal.CreditRial, CultureInfo.InvariantCulture), journal.IsIdempotentReplay);
}
