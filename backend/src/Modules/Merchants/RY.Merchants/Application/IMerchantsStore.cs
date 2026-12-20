using RY.Merchants.Domain;

namespace RY.Merchants.Application;

internal interface IMerchantsStore
{
    Task InitializeAsync(CancellationToken token);
    Task LockAsync(string key, CancellationToken ct);
    Task<string> NextNumberAsync(string type, CancellationToken ct);
    Task<Merchant?> FindAsync(Guid merchantId, CancellationToken ct);
    Task<bool> IdentifierTakenAsync(string identifier, Guid? except, CancellationToken ct);
    Task<MerchantPage<Merchant>> SearchAsync(MerchantFilter filter, CancellationToken ct);
    Task<MerchantMetrics> MetricsAsync(CancellationToken ct);
    Task<T[]> ResourcesAsync<T>(Guid merchantId, CancellationToken ct) where T : MerchantResource;
    Task<T?> ResourceAsync<T>(Guid merchantId, Guid id, CancellationToken ct) where T : MerchantResource;
    Task<Membership[]> MembershipsAsync(Guid identityId, CancellationToken ct);
    Task<Category[]> CategoriesAsync(CancellationToken ct);
    Task<byte[]?> DocumentBytesAsync(Guid docId, CancellationToken ct);
    void Add<T>(T value) where T : class;
    void AddDocumentBytes(Guid docId, byte[] bytes);
    Task SaveAsync(CancellationToken ct);
}
