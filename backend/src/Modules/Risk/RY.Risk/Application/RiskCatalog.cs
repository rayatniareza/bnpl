using System.Text.RegularExpressions;
using RY.Risk.Contracts;
using RY.Risk.Domain;

namespace RY.Risk.Application;

internal sealed class RiskError(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

internal sealed class RiskCatalog(IRiskStore store, TimeProvider clock, RiskRuntime runtime) : IRiskPolicyQuery, IRiskEligibilityPreview
{
    public Task<RiskPolicy[]> ListAsync(CancellationToken ct) => store.ListAsync(ct);

    public async Task<RiskPolicy> GetAsync(Guid id, CancellationToken ct) =>
        await store.GetAsync(id, ct) ?? throw new RiskError(404, "RISK_POLICY_NOT_FOUND");

    public async Task<bool> IsApprovedAsync(Guid versionId, CancellationToken ct) =>
        (await FindVersionAsync(versionId, ct))?.Version.ApprovedAt is not null;

    public async Task<bool> IsEffectiveAsync(Guid versionId, DateTimeOffset at, CancellationToken ct) =>
        await FindVersionAsync(versionId, ct) is { } entry && Effective(entry.Policy, entry.Version, at);

    public async Task<long?> GetMaximumEligibleLimitAsync(Guid policyVersionId, RiskFacts facts, DateTimeOffset at, CancellationToken ct) =>
        await FindVersionAsync(policyVersionId, ct) is { } entry && entry.Version.ApprovedAt is not null && Effective(entry.Policy, entry.Version, at)
            ? RiskEngine.MaximumEligibleLimit(policyVersionId, facts, entry.Version.Rules, at) : null;

    public async Task<(RiskPolicy Policy, RiskPolicyVersion Version)?> FindVersionAsync(Guid versionId, CancellationToken ct)
    {
        var policy = await store.FindVersionAsync(versionId, ct);
        return policy?.Versions.SingleOrDefault(x => x.Id == versionId) is { } version ? (policy, version) : null;
    }

    public static bool Effective(RiskPolicy policy, RiskPolicyVersion version, DateTimeOffset at) => policy.Status == "Active" &&
        version.Status == "Active" && version.EffectiveFrom <= at && (version.EffectiveTo is null || at < version.EffectiveTo);

    public async Task<RiskPolicy> CreateAsync(string? code, string? name, string? description, Guid actor, CancellationToken ct)
    {
        runtime.RequireDevelopment();
        code = code?.Trim().ToUpperInvariant();
        name = name?.Trim();
        if (code is null || !Regex.IsMatch(code, "\\A[A-Z0-9][A-Z0-9-]{1,39}\\z") || string.IsNullOrEmpty(name) ||
            name.Length > 120 || description?.Length > 600) throw new RiskError(400, "INVALID_RISK_POLICY");
        var now = clock.GetUtcNow();
        var policy = new RiskPolicy(Guid.NewGuid(), code, name, description?.Trim() ?? "", "Draft", 1, actor, now, now, []);
        if (!await store.InsertAsync(policy, ct)) throw new RiskError(409, "RISK_POLICY_CODE_EXISTS");
        return policy;
    }

    public async Task<RiskPolicyVersion> SaveDraftAsync(Guid id, Guid? versionId, DateTimeOffset from, DateTimeOffset? to,
        RiskRule[]? rules, Guid actor, CancellationToken ct)
    {
        runtime.RequireDevelopment();
        var policy = await GetAsync(id, ct);
        var old = versionId is { } key ? Find(policy, key) : null;
        if (policy.Status == "Retired" || old is { Status: not "Draft" }) throw new RiskError(409, "RISK_POLICY_NOT_EDITABLE");
        rules ??= old?.Rules ?? RiskEngine.Defaults();
        if (from == default || to <= from || !RiskEngine.Valid(rules)) throw new RiskError(400, "INVALID_RISK_POLICY_VERSION");
        var version = new RiskPolicyVersion(old?.Id ?? Guid.NewGuid(), old?.VersionNumber ?? (policy.Versions.Length + 1), "Draft",
            from.ToUniversalTime(), to?.ToUniversalTime(), rules.OrderBy(r => r.EvaluationOrder).ToArray(), actor);
        await SaveAsync(policy with { Versions = Replace(policy, version) }, ct);
        return version;
    }

    public async Task<RiskPolicyVersion> TransitionVersionAsync(Guid id, Guid versionId, string action, Guid actor, CancellationToken ct)
    {
        runtime.RequireDevelopment();
        var policy = await GetAsync(id, ct);
        var version = Find(policy, versionId);
        var now = clock.GetUtcNow();
        if (policy.Status == "Retired") throw new RiskError(409, "RISK_POLICY_NOT_EDITABLE");
        switch ((action, version.Status))
        {
            case ("submit", "Draft"):
                version = version with { Status = "PendingApproval", SubmittedBy = actor };
                if (policy.Status == "Draft") policy = policy with { Status = "PendingApproval" };
                break;
            case ("approve", "PendingApproval"):
                if (actor == version.PreparedBy || actor == version.SubmittedBy) throw new RiskError(403, "RISK_MAKER_CHECKER_REQUIRED");
                EnsureActivatable(policy, version, now);
                version = version with { Status = "Active", ApprovedBy = actor, ApprovedAt = now };
                if (policy.Status is "Draft" or "PendingApproval") policy = policy with { Status = "Active" };
                break;
            case ("suspend", "Active"): version = version with { Status = "Suspended" }; break;
            case ("resume", "Suspended"):
                EnsureActivatable(policy, version, now);
                version = version with { Status = "Active" }; break;
            case ("retire", "Active" or "Suspended"): version = version with { Status = "Retired" }; break;
            default: throw new RiskError(409, "RISK_INVALID_TRANSITION");
        }
        await SaveAsync(policy with { Versions = Replace(policy, version) }, ct);
        return version;
    }

    public async Task<RiskPolicy> TransitionAsync(Guid id, string action, CancellationToken ct)
    {
        runtime.RequireDevelopment();
        var policy = await GetAsync(id, ct);
        return await SaveAsync(policy with { Status = (action, policy.Status) switch
        {
            ("suspend", "Active") => "Suspended", ("resume", "Suspended") => "Active",
            ("retire", "Draft" or "PendingApproval" or "Active" or "Suspended") => "Retired",
            _ => throw new RiskError(409, "RISK_INVALID_TRANSITION")
        } }, ct);
    }

    private static RiskPolicyVersion Find(RiskPolicy policy, Guid versionId) => policy.Versions.SingleOrDefault(v => v.Id == versionId)
        ?? throw new RiskError(404, "RISK_POLICY_VERSION_NOT_FOUND");

    private static RiskPolicyVersion[] Replace(RiskPolicy policy, RiskPolicyVersion version) =>
        [.. policy.Versions.Where(v => v.Id != version.Id), version];

    private static void EnsureActivatable(RiskPolicy policy, RiskPolicyVersion version, DateTimeOffset now)
    {
        if (version.EffectiveTo <= now) throw new RiskError(409, "RISK_POLICY_EXPIRED");
        if (policy.Versions.Any(v => v.Id != version.Id && v.Status == "Active" &&
            (version.EffectiveTo is null || v.EffectiveFrom < version.EffectiveTo) &&
            (v.EffectiveTo is null || version.EffectiveFrom < v.EffectiveTo))) throw new RiskError(409, "RISK_POLICY_VERSION_OVERLAP");
    }

    private async Task<RiskPolicy> SaveAsync(RiskPolicy policy, CancellationToken ct)
    {
        var updated = policy with { UpdatedAt = clock.GetUtcNow(), ConcurrencyVersion = checked(policy.ConcurrencyVersion + 1) };
        if (!await store.UpdateAsync(updated, policy.ConcurrencyVersion, ct)) throw new RiskError(409, "RISK_CONCURRENCY_CONFLICT");
        return updated;
    }
}
