using System.Collections.Immutable;
using RY.Products.Contracts;

namespace RY.Products.Domain;

internal static class ProductRules
{
    public static bool Effective(ProductTerms p, DateTimeOffset at) => p.Status == "Active" &&
        p.VersionStatus == "Active" && p.EffectiveFrom <= at && (p.EffectiveTo is null || at < p.EffectiveTo);

    public static bool Valid(ProductTerms p) => p.EffectiveFrom != default &&
        (p.EffectiveTo is null || p.EffectiveTo > p.EffectiveFrom) &&
        p.MinimumCreditLimitRial > 0 && p.MaximumCreditLimitRial >= p.MinimumCreditLimitRial &&
        p.MinimumPurchaseAmountRial > 0 && p.MaximumPurchaseAmountRial >= p.MinimumPurchaseAmountRial &&
        p.InitialPaymentBasisPoints is >= 0 and < 10_000 && p.CreditValidityDays is > 0 and <= 3650 &&
        p.GracePeriodDays is >= 0 and <= 365 && p.RiskPolicyVersionId != Guid.Empty &&
        p.FirstPaymentTiming is "AtPurchase" or "NextBillingDate" &&
        (p.FirstPaymentTiming == "AtPurchase") == (p.InitialPaymentBasisPoints > 0) &&
        p.RepaymentFrequency is "Monthly" or "Weekly" &&
        (p.ProductType switch { "PayInFour" => p.InstallmentCount == 4, "PayInTwo" => p.InstallmentCount == 2,
            "PayLater" => p.InstallmentCount == 1 && p.InitialPaymentBasisPoints == 0,
            "CustomInstallment" => p.InstallmentCount is >= 1 and <= 36, _ => false }) &&
        (p.InitialPaymentBasisPoints == 0 || p.InstallmentCount > 1) &&
        (p.Segment != "Corporate" || p.RequiresOrganizationMembership) &&
        ValidIds(p.Restrictions.AllowedOrganizationProgramIds) && ValidIds(p.Restrictions.AllowedMerchantIds) &&
        ValidIds(p.Restrictions.ExcludedMerchantIds) && ValidIds(p.Restrictions.AllowedMerchantCategoryIds) &&
        ValidIds(p.Restrictions.ExcludedMerchantCategoryIds);

    private static bool ValidIds(ImmutableArray<Guid> ids) => ids.IsDefaultOrEmpty ||
        (ids.Length <= 200 && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Length);

    public static (long Initial, long Financed, long[] Future) Preview(ProductTerms product, long amount)
    {
        var initial = (long)((Int128)amount * product.InitialPaymentBasisPoints / 10_000);
        var financed = checked(amount - initial);
        var count = product.InstallmentCount - (product.InitialPaymentBasisPoints > 0 ? 1 : 0);
        var each = financed / count;
        var remainder = financed % count;
        return (initial, financed, Enumerable.Range(0, count).Select(i => each + (i < remainder ? 1 : 0)).ToArray());
    }
}

internal sealed class PurchaseBreakdown : IPurchaseBreakdown
{
    public (long Initial, long Financed, long[] Future) Calculate(ProductTerms terms, long grossRial)
    {
        if (grossRial <= 0 || !ProductRules.Valid(terms)) throw new ArgumentOutOfRangeException(nameof(grossRial));
        var result = ProductRules.Preview(terms, grossRial);
        if (result.Future.Any(amount => amount <= 0) || terms.InitialPaymentBasisPoints > 0 && result.Initial == 0)
            throw new ArgumentOutOfRangeException(nameof(grossRial));
        return result;
    }
}

internal sealed class ProductEligibility : IProductEligibilityService
{
    public ProductEligibilityResult Evaluate(ProductTerms product, ProductEligibilityFacts facts)
    {
        var reasons = ImmutableArray.CreateBuilder<string>();
        if (!ProductRules.Effective(product, facts.At)) reasons.Add("PRODUCT_NOT_EFFECTIVE");
        if (facts.Segment is not ("Individual" or "Corporate") || (product.Segment != "Both" && product.Segment != facts.Segment))
            reasons.Add("CUSTOMER_SEGMENT_INELIGIBLE");
        if (product.RequiresVerifiedKyc && facts.KycVerified != true) reasons.Add("VERIFIED_KYC_REQUIRED");
        if ((product.RequiresOrganizationMembership || facts.Segment == "Corporate") && facts.OrganizationMembershipConfirmed != true)
            reasons.Add("ORGANIZATION_MEMBERSHIP_REQUIRED");
        var r = product.Restrictions;
        if (!Allowed(r.AllowedOrganizationProgramIds, facts.OrganizationProgramId) ||
            (facts.OrganizationProgramId is not null && facts.OrganizationMembershipConfirmed != true)) reasons.Add("ORGANIZATION_PROGRAM_INELIGIBLE");
        if (facts.MerchantId is not null || facts.PurchaseAmountRial is not null)
        {
            if (facts.MerchantId is null || facts.MerchantActive != true || !Allowed(r.AllowedMerchantIds, facts.MerchantId) ||
                Denied(r.ExcludedMerchantIds, facts.MerchantId)) reasons.Add("MERCHANT_INELIGIBLE");
            if (!Allowed(r.AllowedMerchantCategoryIds, facts.MerchantCategoryId) || Denied(r.ExcludedMerchantCategoryIds, facts.MerchantCategoryId) ||
                (!r.ExcludedMerchantCategoryIds.IsDefaultOrEmpty && facts.MerchantCategoryId is null)) reasons.Add("MERCHANT_CATEGORY_INELIGIBLE");
        }
        if (facts.PurchaseAmountRial is { } amount && (amount < product.MinimumPurchaseAmountRial || amount > product.MaximumPurchaseAmountRial))
            reasons.Add("PURCHASE_AMOUNT_OUTSIDE_PRODUCT_LIMITS");
        if (facts.FacilityValidUntil is { } until && facts.At >= until) reasons.Add("FACILITY_EXPIRED");
        return new(reasons.Count == 0, reasons.ToImmutable());
    }

    private static bool Allowed(ImmutableArray<Guid> ids, Guid? id) => ids.IsDefaultOrEmpty || id is { } value && ids.Contains(value);
    private static bool Denied(ImmutableArray<Guid> ids, Guid? id) => !ids.IsDefaultOrEmpty && id is { } value && ids.Contains(value);
}
