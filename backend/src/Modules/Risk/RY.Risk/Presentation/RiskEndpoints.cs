using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Risk.Application;
using RY.Risk.Contracts;
using RY.Risk.Domain;

namespace RY.Risk.Presentation;

internal static class RiskEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/risk").WithTags("Risk").RequireAuthorization("Admin");
        group.AddEndpointFilter(async (context, next) =>
        {
            try { return await next(context); }
            catch (RiskError error)
            {
                return Results.Problem(statusCode: error.Status, extensions: new Dictionary<string, object?> { ["code"] = error.Code });
            }
        });
        var policies = group.MapGroup("/policies");
        policies.MapGet("", async (RiskCatalog catalog, CancellationToken ct) => (await catalog.ListAsync(ct)).Select(Summary))
            .RequireAuthorization("risk.policies.read");
        policies.MapGet("/{id:guid}", async (Guid id, RiskCatalog catalog, CancellationToken ct) => Detail(await catalog.GetAsync(id, ct)))
            .RequireAuthorization("risk.policies.read");
        group.MapGet("/assessments", async (Guid? applicationId, int? page, int? pageSize, RiskAssessments assessments, CancellationToken ct) =>
                (await assessments.ListAsync(applicationId, page ?? 1, pageSize ?? 25, ct)).Select(r => Assessment(r)))
            .RequireAuthorization("risk.assessments.read");
        group.MapGet("/assessments/{id:guid}", async (Guid id, RiskAssessments assessments, CancellationToken ct) =>
        {
            var evidence = await assessments.GetAsync(id, ct);
            return Assessment(evidence.Result, evidence: evidence);
        }).RequireAuthorization("risk.assessments.read");
        if (!app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment()) return;

        policies.MapPost("", async (PolicyInput input, ClaimsPrincipal user, RiskCatalog catalog, IAuditWriter audit, CancellationToken ct) =>
        {
            var actor = Actor(user);
            var p = await catalog.CreateAsync(input.Code, input.DisplayName, input.Description, actor, ct);
            await audit.WriteAsync("Risk", "RiskPolicyCreated", "RiskPolicy", p.Id, actorId: actor);
            return Results.Created($"/api/v1/admin/risk/policies/{p.Id}", Detail(p));
        }).RequireAuthorization("risk.policies.manage");

        policies.MapPost("/{id:guid}/versions", (Guid id, VersionInput input, ClaimsPrincipal user, RiskCatalog catalog, IAuditWriter audit, CancellationToken ct) =>
            Draft(id, null, input, user, catalog, audit, ct)).RequireAuthorization("risk.policies.manage");
        policies.MapPut("/{id:guid}/versions/{versionId:guid}", (Guid id, Guid versionId, VersionInput input, ClaimsPrincipal user,
            RiskCatalog catalog, IAuditWriter audit, CancellationToken ct) => Draft(id, versionId, input, user, catalog, audit, ct))
            .RequireAuthorization("risk.policies.manage");

        foreach (var action in new[] { "submit", "approve", "suspend", "resume", "retire" })
        {
            policies.MapPost($"/{{id:guid}}/versions/{{versionId:guid}}/{action}", async (Guid id, Guid versionId, ClaimsPrincipal user,
                RiskCatalog catalog, IAuditWriter audit, CancellationToken ct) =>
            {
                var actor = Actor(user);
                var version = await catalog.TransitionVersionAsync(id, versionId, action, actor, ct);
                await audit.WriteAsync("Risk", action == "approve" ? "RiskPolicyActivated" : "RiskPolicyVersionTransitioned",
                    "RiskPolicyVersion", version.Id, reasonCode: action, actorId: actor);
                return Version(version);
            }).RequireAuthorization(action == "submit" ? "risk.policies.manage" : "risk.policies.approve");
        }
        foreach (var action in new[] { "suspend", "resume", "retire" })
        {
            policies.MapPost($"/{{id:guid}}/{action}", async (Guid id, ClaimsPrincipal user, RiskCatalog catalog, IAuditWriter audit, CancellationToken ct) =>
            {
                var actor = Actor(user);
                var p = await catalog.TransitionAsync(id, action, ct);
                await audit.WriteAsync("Risk", "RiskPolicyTransitioned", "RiskPolicy", p.Id, reasonCode: action, actorId: actor);
                return Detail(p);
            }).RequireAuthorization("risk.policies.approve");
        }

        group.MapPost("/simulate", async (SimulationInput input, RiskAssessments assessments, CancellationToken ct) =>
            Assessment(await assessments.SimulateAsync(input.RiskPolicyVersionId, input.ProductVersionId, input.CustomerId, input.Scenario,
                PositiveRial(input.RequestedAmountRial), ct), nonBinding: true)).RequireAuthorization("risk.simulate");
    }

    private static async Task<IResult> Draft(Guid id, Guid? versionId, VersionInput input, ClaimsPrincipal user,
        RiskCatalog catalog, IAuditWriter audit, CancellationToken ct)
    {
        var actor = Actor(user);
        var rules = input.Rules?.Select(r => r is null ? throw new RiskError(400, "INVALID_RISK_POLICY_VERSION") :
            new RiskRule(r.RuleCode, r.EvaluationOrder, r.MissingOutcome,
                r.MaximumAmountRial is null ? null : PositiveRial(r.MaximumAmountRial))).ToArray();
        var version = await catalog.SaveDraftAsync(id, versionId, input.EffectiveFrom, input.EffectiveTo, rules, actor, ct);
        await audit.WriteAsync("Risk", "RiskPolicyDraftSaved", "RiskPolicyVersion", version.Id, actorId: actor);
        return Results.Ok(Version(version));
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
        ? id : throw new RiskError(403, "RISK_ACTOR_REQUIRED");
    private static long PositiveRial(string? value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0
        ? amount : throw new RiskError(400, "INVALID_RISK_AMOUNT");
    private static string Rial(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static object Summary(RiskPolicy p) => new { p.Id, p.Code, p.DisplayName, p.Description, p.Status, p.ConcurrencyVersion, p.CreatedAt, p.UpdatedAt };
    private static object Detail(RiskPolicy p) => new { p.Id, p.Code, p.DisplayName, p.Description, p.Status, p.ConcurrencyVersion, p.CreatedAt,
        p.UpdatedAt, versions = p.Versions.OrderBy(v => v.VersionNumber).Select(Version) };
    private static object Version(RiskPolicyVersion v) => new { v.Id, versionId = v.Id, v.VersionNumber, v.Status, v.EffectiveFrom, v.EffectiveTo,
        v.PreparedBy, v.ApprovedBy, v.ApprovedAt, rules = v.Rules.Select(r => new { r.RuleCode, r.EvaluationOrder, r.MissingOutcome,
            maximumAmountRial = r.MaximumAmountRial is { } amount ? Rial(amount) : null }) };
    private static object Assessment(RiskAssessmentResult r, bool nonBinding = false, RiskEvidence? evidence = null) => new
    {
        id = nonBinding ? (Guid?)null : r.Id, customerId = r.CustomerId == Guid.Empty ? (Guid?)null : r.CustomerId,
        creditApplicationId = nonBinding ? (Guid?)null : r.CreditApplicationId, r.ProductVersionId, r.RiskPolicyVersionId, r.AssessedAt,
        recommendation = r.Recommendation.ToString(), recommendedLimitRial = Rial(r.RecommendedLimitRial),
        maximumEligibleLimitRial = Rial(r.MaximumEligibleLimitRial), r.ReasonCodes, r.AssessmentEnvironment, r.CorrelationId, nonBinding,
        rules = r.Rules.Select(x => new { x.RuleCode, x.RuleVersion, x.ApplicableScope, x.EvaluationOrder, outcome = x.Outcome.ToString(),
            x.ReasonCode, x.EvidenceReference, x.EvaluatedAt }),
        requestedAmountRial = evidence is null ? null : Rial(evidence.RequestedAmountRial),
        inputSnapshot = evidence is null ? null : Snapshot(evidence.Facts)
    };
    private static object Snapshot(RiskFacts f) => new { f.CustomerActive, f.KycApproved, f.CustomerInformationComplete, f.CustomerNotSuspended,
        f.ProductActive, f.ProductVersionEffective, f.OrganizationRequired, f.MembershipConfirmed, f.OrganizationActive, f.AgreementEffective,
        f.OrganizationProgramActive, f.ExposureAllowed, f.NoIncompatibleFacility, f.NoDuplicateApplication, f.NoManualRestriction,
        f.RequiresManualApproval, minimumCreditLimitRial = Format(f.MinimumCreditLimitRial), maximumCreditLimitRial = Format(f.MaximumCreditLimitRial),
        employeeCeilingRial = Format(f.EmployeeCeilingRial), aggregateRemainingRial = Format(f.AggregateRemainingRial) };
    private static string? Format(long? amount) => amount is { } value ? Rial(value) : null;

    internal sealed record PolicyInput(string? Code, string? DisplayName, string? Description);
    internal sealed record VersionInput(DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, RuleInput[]? Rules);
    internal sealed record RuleInput(string RuleCode, int EvaluationOrder, string MissingOutcome, string? MaximumAmountRial);
    internal sealed record SimulationInput(Guid RiskPolicyVersionId, Guid ProductVersionId, Guid? CustomerId, string? Scenario, string? RequestedAmountRial);
}
