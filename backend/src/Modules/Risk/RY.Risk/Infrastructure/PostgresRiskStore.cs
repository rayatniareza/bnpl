using System.Text.Json;
using System.Transactions;
using Npgsql;
using RY.Risk.Application;
using RY.Risk.Contracts;

namespace RY.Risk.Infrastructure;

internal sealed class PostgresRiskStore(string postgres) : IRiskStore
{
    public Task<RiskPolicy[]> ListAsync(CancellationToken ct) => Read<RiskPolicy>("SELECT record FROM risk.policies ORDER BY code", ct);
    public async Task<RiskPolicy?> GetAsync(Guid id, CancellationToken ct) =>
        (await Read<RiskPolicy>("SELECT record FROM risk.policies WHERE id=@id", ct, ("id", id))).SingleOrDefault();
    public async Task<RiskPolicy?> FindVersionAsync(Guid versionId, CancellationToken ct) =>
        (await Read<RiskPolicy>(Transaction.Current is null
                ? "SELECT record FROM risk.policies WHERE version_ids @> @ids"
                : "SELECT record FROM risk.policies WHERE version_ids @> @ids FOR SHARE",
            ct, ("ids", new[] { versionId }))).SingleOrDefault();

    public async Task<bool> InsertAsync(RiskPolicy policy, CancellationToken ct) => await Write("""
        INSERT INTO risk.policies (id,code,revision,version_ids,record)
        VALUES (@id,@code,@revision,@versions,CAST(@record AS jsonb)) ON CONFLICT (code) DO NOTHING
        """, ct, ("id", policy.Id), ("code", policy.Code), ("revision", policy.ConcurrencyVersion),
        ("versions", VersionIds(policy)), ("record", JsonSerializer.Serialize(policy))) == 1;

    public async Task<bool> UpdateAsync(RiskPolicy policy, int expected, CancellationToken ct) => await Write("""
        UPDATE risk.policies SET revision=@revision,version_ids=@versions,record=CAST(@record AS jsonb)
        WHERE id=@id AND revision=@expected
        """, ct, ("id", policy.Id), ("revision", policy.ConcurrencyVersion), ("expected", expected),
        ("versions", VersionIds(policy)), ("record", JsonSerializer.Serialize(policy))) == 1;

    public async Task AppendAsync(RiskEvidence assessment, CancellationToken ct) => await Write("""
        INSERT INTO risk.assessments (id,application_id,assessed_at,record)
        VALUES (@id,@app,@at,CAST(@record AS jsonb))
        """, ct, ("id", assessment.Result.Id), ("app", assessment.Result.CreditApplicationId),
        ("at", assessment.Result.AssessedAt), ("record", JsonSerializer.Serialize(assessment)));

    public Task<RiskAssessmentResult[]> ListAssessmentsAsync(Guid? applicationId, int offset, int limit, CancellationToken ct) =>
        applicationId is { } id
        ? Read<RiskAssessmentResult>("SELECT record -> 'Result' FROM risk.assessments WHERE application_id=@app ORDER BY assessed_at DESC,id DESC LIMIT @limit OFFSET @skip",
            ct, ("app", id), ("skip", offset), ("limit", limit))
        : Read<RiskAssessmentResult>("SELECT record -> 'Result' FROM risk.assessments ORDER BY assessed_at DESC,id DESC LIMIT @limit OFFSET @skip",
            ct, ("skip", offset), ("limit", limit));

    public async Task<RiskEvidence?> GetAssessmentAsync(Guid id, CancellationToken ct) =>
        (await Read<RiskEvidence>("SELECT record FROM risk.assessments WHERE id=@id", ct, ("id", id))).SingleOrDefault();

    private static Guid[] VersionIds(RiskPolicy policy) => policy.Versions.Select(v => v.Id).ToArray();

    private async Task<T[]> Read<T>(string sql, CancellationToken ct, params (string Key, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        await using var command = Command(connection, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<T>();
        while (await reader.ReadAsync(ct)) result.Add(JsonSerializer.Deserialize<T>(reader.GetString(0))!);
        return result.ToArray();
    }

    private async Task<int> Write(string sql, CancellationToken ct, params (string Key, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, (string Key, object Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var (key, value) in parameters) command.Parameters.AddWithValue(key, value);
        return command;
    }
}
