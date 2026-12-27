using System.Collections.Immutable;

namespace RY.Credit.Contracts;

public sealed record FacilityView(Guid Id, string FacilityNumber, Guid CustomerId, Guid SourceApplicationId,
    Guid ProductVersionId, string FacilityType, Guid? OrganizationId, Guid? EmployeeMembershipId, Guid? OrganizationProgramId,
    string CreditLimitRial, string UtilizedAmountRial, string ReservedAmountRial, string BlockedAmountRial,
    string ConsumedAmountRial, string RawAvailableRial, string SpendableRial, string Status, bool IsRevolving,
    DateTimeOffset ActivatedAtUtc, DateTimeOffset? ExpiresAtUtc, long ConcurrencyVersion, string Currency = "IRR");

public sealed record CreditPosition(string LimitRial, string UtilizedRial, string ReservedRial, string BlockedRial,
    string ConsumedRial, string Status);

public sealed record MovementView(Guid Id, Guid FacilityId, long SequenceNumber, string MovementType,
    string AmountRial, CreditPosition Previous, CreditPosition Current, string SourceModule, string SourceReferenceId,
    Guid? ActorId, string ReasonCode, DateTimeOffset CreatedAtUtc, string? CorrelationId, string Currency = "IRR");

public sealed record ReservationView(Guid Id, string ReservationNumber, Guid FacilityId, Guid CustomerId,
    Guid MerchantId, Guid? TerminalId, string SourceReferenceId, Guid ProductVersionId, string PurchaseAmountRial,
    string ReservedPrincipalRial, string ImmediatePaymentRial, string Status, DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc, DateTimeOffset? CapturedAtUtc, DateTimeOffset? ReleasedAtUtc,
    Guid? DrawId, string? CaptureReference, long ConcurrencyVersion, string Currency = "IRR");

public sealed record ReserveCredit(Guid FacilityId, Guid CustomerId, Guid MerchantId, Guid? TerminalId,
    long PurchaseAmountRial, string SourceReferenceId, string IdempotencyKey);
public sealed record ReleaseCredit(Guid ReservationId, Guid CustomerId, string IdempotencyKey);
public sealed record CaptureCredit(Guid ReservationId, Guid CustomerId, string CaptureReference,
    string? PaymentConfirmationReference, string IdempotencyKey);
public sealed record RestoreCredit(Guid DrawId, Guid CustomerId, long PrincipalRial, string RestorationReference, string IdempotencyKey);
public sealed record DrawView(Guid Id, Guid ReservationId, Guid FacilityId, Guid CustomerId, string CapturedPrincipalRial,
    string RemainingPrincipalRial, string CaptureReference, string Currency = "IRR");

public enum CreditPaymentOutcome { Unknown, Confirmed, Failed }

/// <summary>Future Payments adapter. Must independently verify reference, reservation, customer, exact amount and outcome.
/// Null means no trusted payment event; Unknown protects an unresolved attempt from automatic expiry.</summary>
public interface ICreditPaymentVerification
{
    Task<CreditPaymentOutcome?> VerifyAsync(CaptureCredit command, long immediatePaymentRial, CancellationToken ct);
}

/// <summary>Future Lending adapter. A trusted event must attest the exact remaining-principal reduction.</summary>
public interface ICreditRestorationVerification
{
    Task<bool> VerifyAsync(RestoreCredit command, bool isDrawReversal, CancellationToken ct);
}

public sealed record ExposureView(string Scope, Guid ScopeId, string ApprovedLimitRial, string UtilizedRial,
    string ReservedRial, string BlockedRial, string? AllocatedLimitCeilingRial, string? ExposureCeilingRial,
    string Currency = "IRR");

public sealed record IntegrityFinding(Guid? FacilityId, string Code, long? SequenceNumber = null);
public sealed record IntegrityView(DateTimeOffset VerifiedAtUtc, int FacilitiesChecked, bool Valid,
    ImmutableArray<IntegrityFinding> Findings);

public interface ICreditFacilityQuery
{
    Task<FacilityView?> GetAsync(Guid facilityId, Guid customerId, CancellationToken ct = default);
    Task<ImmutableArray<FacilityView>> ListAsync(Guid customerId, CancellationToken ct = default);
}

public interface ICreditUtilizationQuery
{
    Task<decimal> TotalUtilizedAsync(CancellationToken ct);
}

public interface ICreditAvailabilityService
{
    Task<string> GetSpendableAsync(Guid facilityId, Guid customerId, CancellationToken ct = default);
}

public interface ICreditReservationService
{
    Task ProtectPaymentAsync(Guid reservationId, Guid customerId, Guid orderId, Guid paymentId, CancellationToken ct);
    Task<ReservationView> ReserveAsync(ReserveCredit command, CancellationToken ct = default);
    Task<ReservationView?> GetReservationAsync(Guid reservationId, Guid customerId, CancellationToken ct = default);
    Task<ReservationView> ReleaseAsync(ReleaseCredit command, CancellationToken ct = default);
    Task<int> ExpireAsync(int batchSize, CancellationToken ct = default);
}

public interface ICreditCaptureService
{
    Task<ReservationView> CaptureAsync(CaptureCredit command, CancellationToken ct = default);
    /// <summary>Consume verified evidence for an expired checkout without creating a draw. The caller must recognize the liability in the same transaction.</summary>
    Task<ReservationView> ResolveLateReceiptAsync(CaptureCredit command, CancellationToken ct = default);
}

public interface ICreditRestorationService
{
    Task<DrawView> RestoreAsync(RestoreCredit command, CancellationToken ct = default);
    Task<DrawView> ReverseDrawAsync(RestoreCredit command, CancellationToken ct = default);
}

public interface ICreditExposureQuery
{
    Task<ExposureView> GetExposureAsync(string scope, Guid scopeId, CancellationToken ct = default);
}

public interface ICreditIntegrityService
{
    Task<IntegrityView> VerifyAsync(Guid? facilityId = null, CancellationToken ct = default);
}

public sealed record OrganizationCreditExposure(string Scope, Guid OrganizationId, Guid? ProgramId, long FacilityCount,
    string FacilityLimitRial, string UtilizedRial, string ReservedRial, string BlockedRial, string Currency = "IRR");
public sealed record CreditReconciliationSnapshot(IntegrityView Integrity, long MovementCount,
    OrganizationCreditExposure[] OrganizationExposures, string Currency = "IRR");

/// <summary>Credit-owned read-only snapshot for finance reconciliation; exposes no mutable credit command.</summary>
public interface ICreditReconciliationQuery
{
    Task<CreditReconciliationSnapshot> SnapshotAsync(CancellationToken ct = default);
}

public sealed class CreditOperationException(string code, int status = 409) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
