using System.Globalization;
using RY.Orders.Contracts;

namespace RY.Orders.Domain;

internal enum Phase
{
    AwaitingCustomer, CheckoutStarted, CreditReserved, AwaitingInitialPayment, ProcessingConfirmation,
    PendingResolution, Confirmed, CancelRequested, Cancelled, Failed, Expired, LatePaymentRefundDue, PartiallyRefunded, Refunded
}

internal sealed record SaleLine(string ProductReference, string Description, int Quantity, long UnitPriceRial, long DiscountRial)
{
    public long Total()
    {
        if (string.IsNullOrWhiteSpace(ProductReference) || ProductReference.Length > 100 || Description is not { Length: > 0 and <= 200 } ||
            Quantity <= 0 || UnitPriceRial <= 0 || DiscountRial < 0) throw new OrderError("order.invalid_line", 400);
        var total = checked(Quantity * UnitPriceRial - DiscountRial);
        return total > 0 ? total : throw new OrderError("order.invalid_discount", 400);
    }

    public static long Gross(SaleLine[] lines, long? invoice)
    {
        if (lines.Length > 200) throw new OrderError("order.too_many_lines", 400);
        if (lines.Length == 0) return invoice is > 0 ? invoice.Value : throw new OrderError("order.invalid_gross", 400);
        try
        {
            var total = lines.Aggregate(0L, (sum, line) => checked(sum + line.Total()));
            if (invoice.HasValue && invoice.Value != total) throw new OrderError("order.invoice_mismatch", 400);
            return total;
        }
        catch (OverflowException) { throw new OrderError("order.amount_overflow", 400); }
    }
}

internal sealed class Purchase
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public long Sequence { get; private set; }
    public string Number => "RY-ORD-" + Sequence.ToString("D8", CultureInfo.InvariantCulture);
    public required Guid MerchantId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid TerminalId { get; init; }
    public required string Reference { get; init; }
    public required string Description { get; init; }
    public required string MerchantName { get; init; }
    public required string Key { get; init; }
    public required string Fingerprint { get; init; }
    public required string TokenHash { get; init; }
    public required string ProtectedToken { get; init; }
    public required string LinesJson { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
    public required DateTimeOffset ExpiresAtUtc { get; init; }
    public required long GrossRial { get; init; }
    public required Guid AgreementId { get; init; }
    public required string AgreementJson { get; init; }
    public required long CommissionRial { get; init; }
    public required long MerchantNetRial { get; init; }
    public Guid? CustomerId { get; private set; }
    public Guid? FacilityId { get; private set; }
    public Guid? ProductVersionId { get; private set; }
    public string? ProductJson { get; private set; }
    public DateTimeOffset? AcceptedAtUtc { get; private set; }
    public Guid? ReservationId { get; private set; }
    public Guid? IntentId { get; private set; }
    public long? PrincipalRial { get; private set; }
    public long? ImmediateRial { get; private set; }
    public Guid? JournalId { get; private set; }
    public Guid? ContractId { get; private set; }
    public Guid? DrawId { get; private set; }
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public Phase Status { get; private set; } = Phase.AwaitingCustomer;
    public long Version { get; private set; } = 1;

    public void Accept(Guid customer, Guid facility, Guid version, string terms, DateTimeOffset now)
    {
        if (customer == Guid.Empty || facility == Guid.Empty || version == Guid.Empty || now >= ExpiresAtUtc || Status != Phase.AwaitingCustomer)
            throw new OrderError("order.unavailable");
        CustomerId = customer;
        FacilityId = facility;
        ProductVersionId = version;
        ProductJson = terms;
        AcceptedAtUtc = now;
        Transition(Phase.CheckoutStarted);
    }

    public void Reserve(Guid reservation, long principal, long immediate)
    {
        if (principal <= 0 || immediate < 0 || GrossRial - immediate != principal || reservation == Guid.Empty)
            throw new OrderError("order.invalid_reservation");
        Transition(Phase.CreditReserved);
        ReservationId = reservation;
        PrincipalRial = principal;
        ImmediateRial = immediate;
    }

    public void StartPayment(Guid? intent)
    {
        if ((ImmediateRial > 0) != intent.HasValue) throw new OrderError("order.invalid_intent");
        Transition(intent.HasValue ? Phase.AwaitingInitialPayment : Phase.ProcessingConfirmation);
        IntentId = intent;
    }

    public void Confirm(Guid journal, Guid contract, Guid draw, DateTimeOffset now)
    {
        if (journal == Guid.Empty || contract == Guid.Empty || draw == Guid.Empty) throw new OrderError("order.missing_effect");
        Transition(Phase.Confirmed);
        (JournalId, ContractId, DrawId, ConfirmedAtUtc) = (journal, contract, draw, now);
    }

    public void Transition(Phase next)
    {
        var valid = (Status, next) switch
        {
            (Phase.AwaitingCustomer, Phase.CheckoutStarted or Phase.Cancelled or Phase.Expired) => true,
            (Phase.CheckoutStarted, Phase.CreditReserved or Phase.Cancelled or Phase.Expired or Phase.Failed) => true,
            (Phase.CreditReserved, Phase.AwaitingInitialPayment or Phase.ProcessingConfirmation or Phase.Failed) => true,
            (Phase.AwaitingInitialPayment, Phase.ProcessingConfirmation or Phase.CancelRequested or Phase.Cancelled or Phase.Expired or Phase.Failed or Phase.PendingResolution) => true,
            (Phase.CancelRequested, Phase.Cancelled) => true,
            (Phase.PendingResolution, Phase.ProcessingConfirmation or Phase.Failed or Phase.Cancelled) => true,
            (Phase.ProcessingConfirmation, Phase.Confirmed or Phase.Failed or Phase.Cancelled or Phase.PendingResolution or Phase.LatePaymentRefundDue or Phase.Expired) => true,
            (Phase.Confirmed or Phase.PartiallyRefunded, Phase.PartiallyRefunded or Phase.Refunded) => true,
            _ => false
        };
        if (!valid) throw new OrderError("order.transition");
        Status = next;
        Version = checked(Version + 1);
    }
}

internal sealed record Transition(Guid OrderId, long Version, string Status, Guid? ActorId, DateTimeOffset AtUtc, string Correlation);
