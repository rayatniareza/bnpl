using RY.Payments.Contracts;

namespace RY.Payments.Domain;

internal sealed class Intent
{
    public Guid Id { get; private set; }
    public PaymentPurpose Purpose { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid PartyId { get; private set; }
    public long AmountRial { get; private set; }
    public string Key { get; private set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public PaymentStatus Status { get; private set; }
    public string CorrelationId { get; private set; } = null!;
    private Intent() { }

    public Intent(PaymentRequest command, DateTimeOffset now, string correlation)
    {
        if (command.BusinessId == Guid.Empty || command.PartyId == Guid.Empty || !Enum.IsDefined(command.Purpose) ||
            command.AmountRial <= 0 || string.IsNullOrWhiteSpace(command.Key) || command.Key.Length > 120)
            throw new PaymentException("payment.invalid");
        Id = Guid.NewGuid();
        (BusinessId, PartyId, Purpose, AmountRial, Key) = (command.BusinessId, command.PartyId, command.Purpose, command.AmountRial, command.Key);
        CreatedAtUtc = now;
        CorrelationId = correlation;
    }

    public bool Matches(PaymentPurpose purpose, Guid business, Guid party, long amount) =>
        Purpose == purpose && BusinessId == business && PartyId == party && AmountRial == amount;

    public Evidence? Verify(Attempt attempt, DateTimeOffset now, string provider = "RY-SIM")
    {
        if (attempt.IntentId != Id || attempt.AmountRial != AmountRial) throw new PaymentException("payment.mismatch");
        if (Status is not (PaymentStatus.Pending or PaymentStatus.PendingResolution)) return null;
        Status = attempt.Mode switch
        {
            Simulation.Success => PaymentStatus.Succeeded,
            Simulation.DelayedSuccess when now >= attempt.VisibleAtUtc => PaymentStatus.Succeeded,
            Simulation.Failure => PaymentStatus.Failed,
            Simulation.Cancel => PaymentStatus.Cancelled,
            _ => PaymentStatus.PendingResolution
        };
        return Status == PaymentStatus.Succeeded
            ? new Evidence(Guid.NewGuid(), Id, Purpose, BusinessId, PartyId, AmountRial, provider, attempt.Reference, now)
            : null;
    }
}

internal sealed record Attempt(Guid IntentId, int SequenceNumber, string Reference, Simulation Mode, long AmountRial,
    DateTimeOffset CreatedAtUtc, DateTimeOffset VisibleAtUtc);
internal sealed record Evidence(Guid Id, Guid IntentId, PaymentPurpose Purpose, Guid BusinessId, Guid PartyId,
    long AmountRial, string Provider, string ProviderReference, DateTimeOffset VerifiedAtUtc);
internal sealed record Consumption(Guid EvidenceId, DateTimeOffset ConsumedAtUtc);
