using System.Collections.Immutable;

namespace RY.Products.Contracts;

public interface IProductCatalogQuery
{
    Task<IReadOnlyList<ProductTerms>> ListEffectiveAsync(DateTimeOffset at, CancellationToken ct);
    Task<ProductTerms?> GetVersionAsync(Guid versionId, CancellationToken ct);
}

public interface IPurchaseBreakdown
{
    (long Initial, long Financed, long[] Future) Calculate(ProductTerms terms, long grossRial);
}

public interface IProductEligibilityService
{
    ProductEligibilityResult Evaluate(ProductTerms product, ProductEligibilityFacts facts);
}

public sealed record ProductRestrictions(
    ImmutableArray<Guid> AllowedOrganizationProgramIds = default,
    ImmutableArray<Guid> AllowedMerchantIds = default,
    ImmutableArray<Guid> ExcludedMerchantIds = default,
    ImmutableArray<Guid> AllowedMerchantCategoryIds = default,
    ImmutableArray<Guid> ExcludedMerchantCategoryIds = default);

public sealed record ProductTerms(Guid ProductId, Guid VersionId, string Code, string DisplayName,
    string ProductType, string Segment, string Status, string VersionStatus, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, long MinimumCreditLimitRial, long MaximumCreditLimitRial,
    long MinimumPurchaseAmountRial, long MaximumPurchaseAmountRial, int InstallmentCount, int InitialPaymentBasisPoints,
    string RepaymentFrequency, string FirstPaymentTiming, int GracePeriodDays, int CreditValidityDays, bool IsRevolving,
    bool AllowsPartialCreditUsage, bool AllowsCombinedPayment, bool RequiresVerifiedKyc,
    bool RequiresOrganizationMembership, bool RequiresManualApproval, Guid RiskPolicyVersionId, ProductRestrictions Restrictions);

public sealed record ProductEligibilityFacts(string Segment, DateTimeOffset At, bool? KycVerified = null,
    bool? OrganizationMembershipConfirmed = null, Guid? OrganizationProgramId = null, Guid? MerchantId = null,
    bool? MerchantActive = null, Guid? MerchantCategoryId = null, long? PurchaseAmountRial = null,
    DateTimeOffset? FacilityValidUntil = null);

public sealed record ProductEligibilityResult(bool Eligible, ImmutableArray<string> ReasonCodes);
