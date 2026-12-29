namespace RY.Identity.Contracts;

/// <summary>Checks an active, ready Admin's current grant without exposing directory or session data.</summary>
public interface IStaffEligibility
{
    const int MaximumCandidates = 100;

    Task<bool> HasGrantAsync(Guid staffId, string permission, CancellationToken ct);
    Task<Guid[]> FilterByGrantAsync(Guid[] candidateIds, string permission, CancellationToken ct);
}
