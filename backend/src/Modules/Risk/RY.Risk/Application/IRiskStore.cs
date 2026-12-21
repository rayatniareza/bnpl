using RY.Risk.Contracts;
using RY.Risk.Domain;

namespace RY.Risk.Application;

internal sealed record RiskPolicy(Guid Id, string Code, string DisplayName, string Description, string Status,
    int ConcurrencyVersion, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, RiskPolicyVersion[] Versions);
internal sealed record RiskPolicyVersion(Guid Id, int VersionNumber, string Status, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, RiskRule[] Rules, Guid PreparedBy, Guid? SubmittedBy = null,
    Guid? ApprovedBy = null, DateTimeOffset? ApprovedAt = null);
internal sealed record RiskEvidence(RiskAssessmentResult Result, RiskFacts Facts, long RequestedAmountRial);

internal interface IRiskStore
{
    Task<RiskPolicy[]> ListAsync(CancellationToken ct);
    Task<RiskPolicy?> GetAsync(Guid id, CancellationToken ct);
    Task<RiskPolicy?> FindVersionAsync(Guid versionId, CancellationToken ct);
    Task<bool> InsertAsync(RiskPolicy policy, CancellationToken ct);
    Task<bool> UpdateAsync(RiskPolicy policy, int expected, CancellationToken ct);
    Task AppendAsync(RiskEvidence assessment, CancellationToken ct);
    Task<RiskAssessmentResult[]> ListAssessmentsAsync(Guid? applicationId, int offset, int limit, CancellationToken ct);
    Task<RiskEvidence?> GetAssessmentAsync(Guid id, CancellationToken ct);
}
