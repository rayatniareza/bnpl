using System.Text.Json;
using Npgsql;
using RY.Products.Application;

namespace RY.Products.Infrastructure;

internal sealed class PostgresProductsStore(string postgres) : IProductsStore
{
    public Task<Product[]> ListAsync(CancellationToken ct) => Read("true", null, ct);
    public async Task<Product?> GetAsync(Guid id, CancellationToken ct) => (await Read("id = @id", id, ct)).SingleOrDefault();
    public async Task<Product?> FindVersionAsync(Guid id, CancellationToken ct) =>
        (await Read("@id = ANY(version_ids)", id, ct, System.Transactions.Transaction.Current is not null)).SingleOrDefault();

    public Task<bool> InsertAsync(Product product, CancellationToken ct) => Write("""
        INSERT INTO products.catalog(id,code,revision,version_ids,record)
        VALUES(@id,@code,@revision,@versions,CAST(@record AS jsonb)) ON CONFLICT(code) DO NOTHING
        """, product, null, ct);

    public Task<bool> UpdateAsync(Product product, int expected, CancellationToken ct) => Write("""
        UPDATE products.catalog SET revision=@revision,version_ids=@versions,record=CAST(@record AS jsonb)
        WHERE id=@id AND revision=@expected
        """, product, expected, ct);

    private async Task<Product[]> Read(string predicate, Guid? id, CancellationToken ct, bool holdTerms = false)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        var guard = holdTerms ? " FOR SHARE" : "";
        await using var command = new NpgsqlCommand($"SELECT record FROM products.catalog WHERE {predicate} ORDER BY code{guard}", connection);
        if (id is { } key) command.Parameters.AddWithValue("id", key);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<Product>();
        while (await reader.ReadAsync(ct)) result.Add(JsonSerializer.Deserialize<Product>(reader.GetString(0))!);
        return result.ToArray();
    }

    private async Task<bool> Write(string sql, Product product, int? expected, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(postgres);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", product.Id);
        if (expected is null) command.Parameters.AddWithValue("code", product.Code);
        else command.Parameters.AddWithValue("expected", expected.Value);
        command.Parameters.AddWithValue("revision", product.ConcurrencyVersion);
        command.Parameters.AddWithValue("versions", product.Versions.Select(v => v.Id).ToArray());
        command.Parameters.AddWithValue("record", JsonSerializer.Serialize(product));
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }
}
