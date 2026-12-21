using System.Collections.Immutable;
using RY.Credit.Contracts;

namespace RY.Credit.Application;

internal sealed record CapacityPage<T>(ImmutableArray<T> Items, int Total, int Page, int PageSize);
internal sealed record AdjustmentView(Guid Id, Guid FacilityId, string Action, string AmountRial, string Reason,
    string Status, Guid RequestedBy, Guid? ApprovedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset? ApprovedAtUtc);
internal sealed record CapacitySummary(string CreditLimitRial, string UtilizedAmountRial, string ReservedAmountRial,
    string BlockedAmountRial, string RawAvailableRial, string SpendableRial, string Currency = "IRR");

internal interface ICapacityOperations
{
    Task<CapacityPage<FacilityView>> Facilities(Guid? customer, string? status, int page, int size, CancellationToken ct);
    Task<FacilityView> FacilityDetails(Guid id, Guid? customer, CancellationToken ct);
    Task<CapacityPage<ReservationView>> Reservations(Guid? facility, Guid? customer, string? status, int page, int size, CancellationToken ct);
    Task<ReservationView> ReservationDetails(Guid id, CancellationToken ct);
    Task<CapacityPage<MovementView>> Movements(Guid? facility, Guid? customer, int page, int size, CancellationToken ct);
    Task<CapacitySummary> Summary(Guid customer, CancellationToken ct);
    Task<CapacityPage<AdjustmentView>> Adjustments(Guid? facility, int page, int size, CancellationToken ct);
    Task<AdjustmentView> RequestAdjustment(Guid facility, string? action, string? amount, string? reason, string? key, Guid actor, CancellationToken ct);
    Task<AdjustmentView> ApproveAdjustment(Guid id, string? key, Guid actor, CancellationToken ct);
    Task<FacilityView> Transition(Guid id, string action, string? amount, string? reason, string? key, Guid actor, CancellationToken ct);
}
