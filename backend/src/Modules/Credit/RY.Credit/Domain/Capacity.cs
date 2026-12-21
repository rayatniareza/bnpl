using RY.Credit.Contracts;

namespace RY.Credit.Domain;

internal enum FacilityStatus { Active = 1, Frozen, Suspended, Expired, Closed, PendingActivation }
internal enum ReservationStatus { Active = 1, Captured, Released, Expired, PendingResolution }
internal enum AdjustmentAction { IncreaseLimit = 1, DecreaseLimit }
internal enum AdjustmentStatus { Pending = 1, Approved, Rejected }

internal readonly record struct Position(long Limit, long Utilized, long Reserved, long Blocked, long Consumed, FacilityStatus Status)
{
    internal long Available(bool revolving)
    {
        var obligations = (decimal)(revolving ? Utilized : Consumed) + Reserved + Blocked;
        if (Limit < 0 || Utilized < 0 || Reserved < 0 || Blocked < 0 ||
            (revolving ? Consumed != 0 : Consumed < Utilized) || obligations > Limit)
            throw new CreditOperationException("credit.inconsistent_capacity");
        return (long)(Limit - obligations);
    }
}

internal sealed class CreditFacility
{
    public Guid Id { get; set; }
    public string FacilityNumber { get; set; } = "";
    public Guid CustomerId { get; set; }
    public Guid SourceApplicationId { get; set; }
    public Guid ProductVersionId { get; set; }
    public Guid? OrganizationId { get; set; }
    public Guid? EmployeeMembershipId { get; set; }
    public Guid? OrganizationProgramId { get; set; }
    public Guid? OrganizationContractId { get; set; }
    public long CreditLimitRial { get; set; }
    public long UtilizedAmountRial { get; set; }
    public long ReservedAmountRial { get; set; }
    public long BlockedAmountRial { get; set; }
    public long ConsumedAmountRial { get; set; }
    public FacilityStatus Status { get; set; }
    public bool IsRevolving { get; set; }
    public DateTimeOffset ActivatedAtUtc { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public long ConcurrencyVersion { get; set; }
    public Position Position => new(CreditLimitRial, UtilizedAmountRial, ReservedAmountRial, BlockedAmountRial, ConsumedAmountRial, Status);

    public void Apply(Position position, DateTimeOffset now)
    {
        _ = position.Available(IsRevolving);
        (CreditLimitRial, UtilizedAmountRial, ReservedAmountRial, BlockedAmountRial, ConsumedAmountRial, Status) = position;
        UpdatedAtUtc = now;
        ConcurrencyVersion = checked(ConcurrencyVersion + 1);
    }
}

internal sealed class CreditReservation
{
    public Guid Id { get; set; }
    public string ReservationNumber { get; set; } = "";
    public Guid FacilityId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid MerchantId { get; set; }
    public Guid? TerminalId { get; set; }
    public Guid ProductVersionId { get; set; }
    public string SourceModule { get; set; } = "";
    public string SourceReferenceId { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public long PurchaseAmountRial { get; set; }
    public long ReservedPrincipalRial { get; set; }
    public long ImmediatePaymentRial { get; set; }
    public ReservationStatus Status { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? CapturedAtUtc { get; set; }
    public DateTimeOffset? ReleasedAtUtc { get; set; }
    public Guid? DrawId { get; set; }
    public string? CaptureReference { get; set; }
    public string? PaymentConfirmationReference { get; set; }
    public long ConcurrencyVersion { get; set; } = 1;
}

internal sealed class CreditDraw
{
    public Guid Id { get; set; }
    public Guid ReservationId { get; set; }
    public Guid FacilityId { get; set; }
    public Guid CustomerId { get; set; }
    public string CaptureReference { get; set; } = "";
    public long CapturedPrincipalRial { get; set; }
    public long RemainingPrincipalRial { get; set; }
    public long ReversedPrincipalRial { get; set; }
    public DateTimeOffset CapturedAtUtc { get; set; }
    public long ConcurrencyVersion { get; set; } = 1;
}

internal sealed class CreditMovement
{
    public Guid Id { get; set; }
    public Guid FacilityId { get; set; }
    public long SequenceNumber { get; set; }
    public string MovementType { get; set; } = "";
    public long AmountRial { get; set; }
    public string SourceModule { get; set; } = "";
    public string SourceReferenceId { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public long PreviousLimitRial { get; set; }
    public long PreviousUtilizedRial { get; set; }
    public long PreviousReservedRial { get; set; }
    public long PreviousBlockedRial { get; set; }
    public long PreviousConsumedRial { get; set; }
    public FacilityStatus PreviousStatus { get; set; }
    public long NewLimitRial { get; set; }
    public long NewUtilizedRial { get; set; }
    public long NewReservedRial { get; set; }
    public long NewBlockedRial { get; set; }
    public long NewConsumedRial { get; set; }
    public FacilityStatus NewStatus { get; set; }
    public Guid? ActorId { get; set; }
    public string ReasonCode { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public string? CorrelationId { get; set; }
    public Position Before => new(PreviousLimitRial, PreviousUtilizedRial, PreviousReservedRial, PreviousBlockedRial, PreviousConsumedRial, PreviousStatus);
    public Position After => new(NewLimitRial, NewUtilizedRial, NewReservedRial, NewBlockedRial, NewConsumedRial, NewStatus);
}

internal sealed class CreditOperation
{
    public string Scope { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string? BusinessReference { get; set; }
    public string ResponseJson { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
}

internal sealed class CreditAdjustment
{
    public Guid Id { get; set; }
    public Guid FacilityId { get; set; }
    public AdjustmentAction Action { get; set; }
    public long AmountRial { get; set; }
    public string Reason { get; set; } = "";
    public AdjustmentStatus Status { get; set; }
    public Guid RequestedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public long ConcurrencyVersion { get; set; } = 1;
}
