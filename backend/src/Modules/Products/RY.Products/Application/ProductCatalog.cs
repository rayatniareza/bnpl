using System.Text.RegularExpressions;
using RY.Products.Contracts;
using RY.Products.Domain;
using RY.Risk.Contracts;

namespace RY.Products.Application;

internal sealed record Product(Guid Id, string Code, string DisplayName, string Description, string ProductType,
    string Segment, string Status, int ConcurrencyVersion, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    ProductVersion[] Versions);
internal sealed record ProductVersion(Guid Id, int VersionNumber, string Status, Guid PreparedBy, Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt, ProductTerms Terms, Guid? SubmittedBy = null);
internal sealed class ProductError(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

internal sealed class ProductCatalog(IProductsStore store, IRiskPolicyQuery risk, TimeProvider clock) : IProductCatalogQuery
{
    public Task<Product[]> ListAsync(CancellationToken ct) => store.ListAsync(ct);
    public async Task<Product> GetAsync(Guid id, CancellationToken ct) => await store.GetAsync(id, ct) ?? throw new ProductError(404, "PRODUCT_NOT_FOUND");

    public async Task<IReadOnlyList<ProductTerms>> ListEffectiveAsync(DateTimeOffset at, CancellationToken ct)
    {
        var terms = new List<ProductTerms>();
        foreach (var product in await ListAsync(ct))
        foreach (var version in product.Versions)
        {
            var value = Terms(product, version);
            if (ProductRules.Effective(value, at) && await risk.IsEffectiveAsync(value.RiskPolicyVersionId, at, ct)) terms.Add(value);
        }
        return terms.AsReadOnly();
    }

    public async Task<ProductTerms?> GetVersionAsync(Guid versionId, CancellationToken ct)
    {
        var product = await store.FindVersionAsync(versionId, ct);
        return product?.Versions.SingleOrDefault(x => x.Id == versionId) is { } v ? Terms(product, v) : null;
    }

    private static ProductTerms Terms(Product p, ProductVersion v) => v.Terms with { Status = p.Status, VersionStatus = v.Status };

    public async Task<Product> CreateAsync(string? code, string? name, string? description, string? type, string? segment, CancellationToken ct)
    {
        code = code?.Trim().ToUpperInvariant();
        name = name?.Trim();
        if (code is null || !Regex.IsMatch(code, "\\A[A-Z0-9][A-Z0-9-]{1,39}\\z") || string.IsNullOrEmpty(name) || name.Length > 120 ||
            description?.Length > 600 || type is not ("PayInFour" or "PayInTwo" or "PayLater" or "CustomInstallment") ||
            segment is not ("Individual" or "Corporate" or "Both")) throw new ProductError(400, "INVALID_PRODUCT");
        var now = clock.GetUtcNow();
        var p = new Product(Guid.NewGuid(), code, name, description?.Trim() ?? "", type, segment, "Draft", 1, now, now, []);
        if (!await store.InsertAsync(p, ct)) throw new ProductError(409, "PRODUCT_CODE_EXISTS");
        return p;
    }

    public async Task<ProductVersion> DraftAsync(Guid id, Guid? versionId, ProductTerms terms, Guid actor, CancellationToken ct)
    {
        var p = await GetAsync(id, ct);
        var old = versionId is { } key ? Find(p, key) : null;
        if (p.Status is "Retired" or "Expired" || old is { Status: not "Draft" }) throw new ProductError(409, "PRODUCT_NOT_EDITABLE");
        var v = new ProductVersion(old?.Id ?? Guid.NewGuid(), old?.VersionNumber ?? (p.Versions.Length + 1), "Draft", actor, null, null,
            terms with { ProductId = id, Code = p.Code, DisplayName = p.DisplayName, ProductType = p.ProductType, Segment = p.Segment });
        v = v with { Terms = v.Terms with { VersionId = v.Id } };
        if (!ProductRules.Valid(v.Terms) || !await risk.IsApprovedAsync(terms.RiskPolicyVersionId, ct))
            throw new ProductError(400, "INVALID_PRODUCT_TERMS");
        await Save(p, p with { Versions = Replace(p, v) }, ct);
        return v;
    }

    public async Task<ProductVersion> TransitionVersionAsync(Guid id, Guid versionId, string action, Guid actor, CancellationToken ct)
    {
        var p = await GetAsync(id, ct);
        var v = Find(p, versionId);
        var now = clock.GetUtcNow();
        if (p.Status is "Retired" or "Expired") throw new ProductError(409, "PRODUCT_NOT_EDITABLE");
        switch ((action, v.Status))
        {
            case ("submit", "Draft"):
                v = v with { Status = "PendingApproval", SubmittedBy = actor };
                if (p.Status == "Draft") p = p with { Status = "PendingApproval" };
                break;
            case ("approve", "PendingApproval"):
                if (v.PreparedBy == actor || v.SubmittedBy == actor) throw new ProductError(403, "PRODUCT_MAKER_CHECKER_REQUIRED");
                if (v.Terms.EffectiveTo <= now || !await risk.IsEffectiveAsync(v.Terms.RiskPolicyVersionId,
                        v.Terms.EffectiveFrom > now ? v.Terms.EffectiveFrom : now, ct)) throw new ProductError(409, "PRODUCT_POLICY_NOT_EFFECTIVE");
                CheckOverlap(p, v);
                v = v with { Status = "Active", ApprovedBy = actor, ApprovedAt = now };
                if (p.Status is "Draft" or "PendingApproval") p = p with { Status = "Active" };
                break;
            case ("suspend", "Active"): v = v with { Status = "Suspended" }; break;
            case ("resume", "Suspended"):
                if (v.Terms.EffectiveTo <= now) throw new ProductError(409, "PRODUCT_VERSION_EXPIRED");
                CheckOverlap(p, v);
                v = v with { Status = "Active" }; break;
            case ("retire", "Active" or "Suspended"): v = v with { Status = "Retired" }; break;
            default: throw new ProductError(409, "PRODUCT_INVALID_TRANSITION");
        }
        await Save(p, p with { Versions = Replace(p, v) }, ct);
        return v;
    }

    public async Task<Product> TransitionAsync(Guid id, string action, CancellationToken ct)
    {
        var p = await GetAsync(id, ct);
        return await Save(p, p with { Status = (action, p.Status) switch
        {
            ("suspend", "Active") => "Suspended", ("resume", "Suspended") => "Active",
            ("expire", "Active" or "Suspended") when p.Versions.All(v => v.Status != "Active" || v.Terms.EffectiveTo <= clock.GetUtcNow()) => "Expired",
            ("retire", "Draft" or "PendingApproval" or "Active" or "Suspended" or "Expired") => "Retired",
            _ => throw new ProductError(409, "PRODUCT_INVALID_TRANSITION")
        } }, ct);
    }

    public async Task<(Guid VersionId, int Count, long Initial, long Financed, long[] Future)> PreviewAsync(Guid id, Guid? versionId, long amount, CancellationToken ct)
    {
        var p = await GetAsync(id, ct);
        var v = versionId is { } key ? Find(p, key) : p.Versions.FirstOrDefault(x => ProductRules.Effective(Terms(p, x), clock.GetUtcNow()))
            ?? throw new ProductError(404, "PRODUCT_VERSION_NOT_FOUND");
        if (amount < v.Terms.MinimumPurchaseAmountRial || amount > v.Terms.MaximumPurchaseAmountRial)
            throw new ProductError(400, "PURCHASE_AMOUNT_OUTSIDE_PRODUCT_LIMITS");
        var (initial, financed, future) = ProductRules.Preview(v.Terms, amount);
        return (v.Id, v.Terms.InstallmentCount, initial, financed, future);
    }

    private static ProductVersion Find(Product p, Guid id) => p.Versions.SingleOrDefault(x => x.Id == id) ?? throw new ProductError(404, "PRODUCT_VERSION_NOT_FOUND");
    private static ProductVersion[] Replace(Product p, ProductVersion v) => [.. p.Versions.Where(x => x.Id != v.Id), v];
    private static void CheckOverlap(Product p, ProductVersion v)
    {
        if (p.Versions.Any(x => x.Id != v.Id && x.Status == "Active" &&
            (v.Terms.EffectiveTo is null || x.Terms.EffectiveFrom < v.Terms.EffectiveTo) &&
            (x.Terms.EffectiveTo is null || v.Terms.EffectiveFrom < x.Terms.EffectiveTo))) throw new ProductError(409, "PRODUCT_VERSION_OVERLAP");
    }

    private async Task<Product> Save(Product original, Product updated, CancellationToken ct)
    {
        updated = updated with { UpdatedAt = clock.GetUtcNow(), ConcurrencyVersion = checked(original.ConcurrencyVersion + 1) };
        if (!await store.UpdateAsync(updated, original.ConcurrencyVersion, ct)) throw new ProductError(409, "PRODUCT_CONCURRENCY_CONFLICT");
        return updated;
    }
}
