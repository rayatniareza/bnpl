using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RY.Audit.Contracts;
using RY.Risk;
using RY.Risk.Application;
using RY.Risk.Contracts;

namespace RY.IntegrationTests;

[Collection(nameof(PostgresFixture))]
public sealed class RiskPersistenceTests(PostgresFixture database)
{
    [Fact]
    public async Task Risk_migration_is_repeatable_and_evidence_is_immutable()
    {
        await using var container = Services(Environments.Development);
        await using var scope = container.CreateAsyncScope();
        var ct = CancellationToken.None;
        await RiskModule.MigrateAsync(scope.ServiceProvider, ct);
        await RiskModule.MigrateAsync(scope.ServiceProvider, ct);
        var policy = DevelopmentRiskReferences.DefaultPolicyVersionId;
        Assert.True(await scope.ServiceProvider.GetRequiredService<IRiskPolicyQuery>().IsEffectiveAsync(policy, DateTimeOffset.UtcNow, ct));

        var facts = new RiskFacts(true, true, true, true, true, true, 1, 200, AggregateRemainingRial: 100,
            ExposureAllowed: true, NoIncompatibleFacility: true, NoDuplicateApplication: true, NoManualRestriction: true);
        var request = new RiskAssessmentRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), policy, 100, facts);
        var assessment = await scope.ServiceProvider.GetRequiredService<IRiskAssessmentService>().AssessAsync(request, ct);
        Assert.Equal(100, assessment.RecommendedLimitRial);
        await using var db = new NpgsqlConnection(database.Connection);
        await db.OpenAsync(ct);
        await using var select = new NpgsqlCommand("SELECT (record->'Facts'->>'CustomerActive')::bool FROM risk.assessments WHERE id=@id", db);
        select.Parameters.AddWithValue("id", assessment.Id);
        Assert.Equal(true, await select.ExecuteScalarAsync(ct));
        await using var mutate = new NpgsqlCommand("UPDATE risk.assessments SET record='{}'::jsonb WHERE id=@id", db);
        mutate.Parameters.AddWithValue("id", assessment.Id);
        var error = await Assert.ThrowsAsync<PostgresException>(() => mutate.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        await using var editPolicy = new NpgsqlCommand("""
            UPDATE risk.policies SET record=jsonb_set(record,'{Versions,0,Rules}','[]'::jsonb) WHERE code='RY-DEV-BASELINE'
            """, db);
        Assert.Equal(PostgresErrorCodes.CheckViolation,
            (await Assert.ThrowsAsync<PostgresException>(() => editPolicy.ExecuteNonQueryAsync(ct))).SqlState);
    }

    [Fact]
    public async Task Risk_lifecycle_checks_maker_and_windows_and_simulation_writes_no_assessment()
    {
        await using var container = Services(Environments.Development);
        await using var scope = container.CreateAsyncScope();
        var ct = CancellationToken.None;
        await RiskModule.MigrateAsync(scope.ServiceProvider, ct);
        var catalog = scope.ServiceProvider.GetRequiredService<RiskCatalog>();
        var assessments = scope.ServiceProvider.GetRequiredService<RiskAssessments>();
        var maker = Guid.NewGuid();
        var checker = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow.AddDays(-1);
        var end = start.AddDays(2);
        var policy = await catalog.CreateAsync($"RISK-{Guid.NewGuid():N}", "Development lifecycle test", null, maker, ct);
        var draft = await catalog.SaveDraftAsync(policy.Id, null, start, end, null, maker, ct);
        Assert.False(await catalog.IsApprovedAsync(draft.Id, ct));
        await catalog.TransitionVersionAsync(policy.Id, draft.Id, "submit", maker, ct);
        Assert.Equal(403, (await Assert.ThrowsAsync<RiskError>(() => catalog.TransitionVersionAsync(policy.Id, draft.Id, "approve", maker, ct))).Status);
        await catalog.TransitionVersionAsync(policy.Id, draft.Id, "approve", checker, ct);
        Assert.True(await catalog.IsEffectiveAsync(draft.Id, start, ct));
        Assert.False(await catalog.IsEffectiveAsync(draft.Id, end, ct));

        var overlap = await catalog.SaveDraftAsync(policy.Id, null, start.AddHours(1), end.AddHours(1), null, maker, ct);
        await catalog.TransitionVersionAsync(policy.Id, overlap.Id, "submit", maker, ct);
        Assert.Equal("RISK_POLICY_VERSION_OVERLAP", (await Assert.ThrowsAsync<RiskError>(() =>
            catalog.TransitionVersionAsync(policy.Id, overlap.Id, "approve", checker, ct))).Code);
        await catalog.TransitionVersionAsync(policy.Id, draft.Id, "suspend", checker, ct);
        Assert.False(await catalog.IsEffectiveAsync(draft.Id, DateTimeOffset.UtcNow, ct));
        Assert.True(await catalog.IsApprovedAsync(draft.Id, ct));

        await using var db = new NpgsqlConnection(database.Connection);
        await db.OpenAsync(ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM risk.assessments", db);
        var before = await count.ExecuteScalarAsync(ct);
        var simulated = await assessments.SimulateAsync(draft.Id, Guid.NewGuid(), null, "Eligible", 10_000_000, ct);
        Assert.Equal(Guid.Empty, simulated.Id);
        Assert.Equal(RiskRecommendation.EligibleForReview, simulated.Recommendation);
        Assert.Equal(before, await count.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task Risk_mutations_are_blocked_outside_development()
    {
        await using var container = Services(Environments.Production);
        await using var scope = container.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<RiskCatalog>();
        Assert.Equal("RISK_DEVELOPMENT_ONLY", (await Assert.ThrowsAsync<RiskError>(() =>
            catalog.CreateAsync("RISK-TEST", "Not persisted", null, Guid.NewGuid(), default))).Code);
        var service = scope.ServiceProvider.GetRequiredService<IRiskAssessmentService>();
        Assert.Equal("RISK_DEVELOPMENT_ONLY", (await Assert.ThrowsAsync<RiskError>(() =>
            service.AssessAsync(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, new(null, null, null, null,
                null, null, null, null)), default))).Code);
    }

    private ServiceProvider Services(string environment)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new EnvironmentStub { EnvironmentName = environment });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IAuditWriter>(new AuditStub());
        RiskModule.Register(services, database.Connection);
        return services.BuildServiceProvider();
    }

    private sealed class EnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "RiskTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class AuditStub : IAuditWriter
    {
        public Task WriteAsync(string module, string action, string targetType, Guid targetId, string outcome = "Success",
            string? reasonCode = null, Guid? actorId = null, CancellationToken ct = default) => Task.CompletedTask;
    }
}
