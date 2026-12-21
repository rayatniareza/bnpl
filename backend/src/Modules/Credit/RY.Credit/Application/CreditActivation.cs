using RY.Credit.Contracts;

namespace RY.Credit.Application;

internal sealed record ActivateFacility(Guid ApplicationId, Guid CustomerId, Guid ProductVersionId, long LimitRial,
    bool IsRevolving, DateTimeOffset? ExpiresAtUtc, Guid ActorId, Guid? OrganizationId = null,
    Guid? EmployeeMembershipId = null, Guid? OrganizationProgramId = null, Guid? OrganizationContractId = null);

internal interface ICreditActivation
{
    Task<FacilityView> ActivateAsync(ActivateFacility command, CancellationToken ct);
    Task CheckAllocationAsync(ActivateFacility command, CancellationToken ct);
}
