namespace RY.Products.Application;

internal interface IProductsStore
{
    Task<Product[]> ListAsync(CancellationToken ct);
    Task<Product?> GetAsync(Guid id, CancellationToken ct);
    Task<Product?> FindVersionAsync(Guid id, CancellationToken ct);
    Task<bool> InsertAsync(Product product, CancellationToken ct);
    Task<bool> UpdateAsync(Product product, int expected, CancellationToken ct);
}
