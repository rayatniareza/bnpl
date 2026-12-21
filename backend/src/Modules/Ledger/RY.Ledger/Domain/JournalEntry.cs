using System.Globalization;
using RY.Ledger.Contracts;
using RY.SharedKernel;

namespace RY.Ledger.Domain;

internal sealed record JournalLine(Guid AccountId, Guid? PartyId, string Direction, Money Amount,
    string? Description = null, string? BusinessReferenceType = null, string? BusinessReferenceId = null)
{
    internal JournalLine Invert() => this with { Direction = Direction == "Debit" ? "Credit" : "Debit" };

    internal static Money Parse(string value, string currency)
    {
        if (currency != "IRR") throw new LedgerException("ledger.currency");
        if (value is not { Length: > 0 and <= 19 } || !value.All(char.IsAsciiDigit) ||
            !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
            throw new LedgerException("ledger.amount");
        return new Money(amount, currency);
    }
}

internal sealed class JournalEntry
{
    public IReadOnlyList<JournalLine> Lines { get; }
    public Money Debit { get; }
    public Money Credit { get; }

    public JournalEntry(IEnumerable<JournalLine> lines, string currency, bool draft = false)
    {
        if (currency != "IRR") throw new LedgerException("ledger.currency");
        Lines = Array.AsReadOnly(lines.Take(501).ToArray());
        if (Lines.Count > 500 || Lines.Count < (draft ? 1 : 2)) throw new LedgerException("ledger.line_count");
        try
        {
            foreach (var line in Lines)
            {
                if (line.Amount.AmountRial <= 0) throw new LedgerException("ledger.amount");
                if (line.AccountId == Guid.Empty || line.PartyId == Guid.Empty)
                    throw new LedgerException("ledger.invalid_reference");
                if (line.Direction == "Debit") Debit += line.Amount;
                else if (line.Direction == "Credit") Credit += line.Amount;
                else throw new LedgerException("ledger.direction");
            }
        }
        catch (OverflowException) { throw new LedgerException("ledger.overflow"); }
        if (!draft && Debit != Credit) throw new LedgerException("ledger.unbalanced");
    }

    public JournalEntry Reverse() => new(Lines.Select(l => l.Invert()), "IRR");

    public static void CheckTransition(string source, string destination, Guid maker, Guid actor)
    {
        if (actor == Guid.Empty) throw new LedgerException("ledger.actor", 403);
        switch (source, destination)
        {
            case ("Draft", "Draft" or "PendingApproval" or "Cancelled"):
                if (maker != actor) throw new LedgerException("ledger.not_maker", 403);
                break;
            case ("PendingApproval", "Posted" or "Rejected"):
                if (maker == actor) throw new LedgerException("ledger.maker_checker", 403);
                break;
            default: throw new LedgerException("ledger.invalid_state", 409);
        }
    }
}
