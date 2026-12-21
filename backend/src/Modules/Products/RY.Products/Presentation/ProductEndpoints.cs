using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Products.Application;
using RY.Products.Contracts;

namespace RY.Products.Presentation;

internal static class ProductEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        if (!app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment()) return;
        var group = app.MapGroup("/api/v1/admin/products").WithTags("Products").RequireAuthorization("Admin");
        group.AddEndpointFilter(async (context, next) =>
        {
            try { return await next(context); }
            catch (ProductError error) { return Results.Problem(statusCode: error.Status, extensions: new Dictionary<string, object?> { ["code"] = error.Code }); }
        });
        group.MapGet("", async (ProductCatalog service, CancellationToken ct) => (await service.ListAsync(ct)).Select(Detail)).RequireAuthorization("products.read");
        group.MapGet("/{id:guid}", async (Guid id, ProductCatalog service, CancellationToken ct) => Detail(await service.GetAsync(id, ct))).RequireAuthorization("products.read");
        group.MapPost("", async (ProductInput input, ProductCatalog service, IAuditWriter audit, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var product = await service.CreateAsync(input.Code, input.DisplayName, input.Description, input.ProductType, input.Segment, ct);
            await audit.WriteAsync("Products", "ProductCreated", "Product", product.Id, actorId: Actor(user));
            return Detail(product);
        }).RequireAuthorization("products.manage");
        group.MapPost("/{id:guid}/versions", (Guid id, VersionInput input, ProductCatalog service, IAuditWriter audit, ClaimsPrincipal user, CancellationToken ct) => Draft(id, null, input, service, audit, user, ct)).RequireAuthorization("products.manage");
        group.MapPut("/{id:guid}/versions/{versionId:guid}", (Guid id, Guid versionId, VersionInput input, ProductCatalog service, IAuditWriter audit, ClaimsPrincipal user, CancellationToken ct) => Draft(id, versionId, input, service, audit, user, ct)).RequireAuthorization("products.manage");
        foreach (var action in new[] { "submit", "approve", "suspend", "resume", "retire" })
            group.MapPost($"/{{id:guid}}/versions/{{versionId:guid}}/{action}", async (Guid id, Guid versionId, ProductCatalog service, IAuditWriter audit, ClaimsPrincipal user, CancellationToken ct) =>
            {
                var version = await service.TransitionVersionAsync(id, versionId, action, Actor(user), ct);
                await audit.WriteAsync("Products", "ProductVersionTransitioned", "ProductVersion", versionId, reasonCode: action, actorId: Actor(user));
                return Version(version);
            }).RequireAuthorization(action == "submit" ? "products.manage" : "products.approve");
        foreach (var action in new[] { "suspend", "resume", "expire", "retire" })
            group.MapPost($"/{{id:guid}}/{action}", async (Guid id, ProductCatalog service, IAuditWriter audit, ClaimsPrincipal user, CancellationToken ct) =>
            {
                var product = await service.TransitionAsync(id, action, ct);
                await audit.WriteAsync("Products", "ProductTransitioned", "Product", id, reasonCode: action, actorId: Actor(user));
                return Detail(product);
            }).RequireAuthorization("products.approve");
        group.MapPost("/{id:guid}/preview", async (Guid id, PreviewInput input, ProductCatalog service, CancellationToken ct) =>
        {
            var amount = Rial(input.PurchaseAmountRial);
            var result = await service.PreviewAsync(id, input.VersionId, amount, ct);
            return new { result.VersionId, InstallmentCount = result.Count, PurchaseAmountRial = Text(amount), InitialPaymentRial = Text(result.Initial), FinancedPrincipalRial = Text(result.Financed), FutureInstallmentsRial = result.Future.Select(Text), Illustrative = true };
        }).RequireAuthorization("products.read");
    }

    private static async Task<object> Draft(Guid id, Guid? versionId, VersionInput input, ProductCatalog service, IAuditWriter audit, ClaimsPrincipal user, CancellationToken ct)
    {
        var terms = new ProductTerms(id, default, "", "", "", "", "Draft", "Draft", input.EffectiveFrom, input.EffectiveTo,
            Rial(input.MinimumCreditLimitRial), Rial(input.MaximumCreditLimitRial), Rial(input.MinimumPurchaseAmountRial), Rial(input.MaximumPurchaseAmountRial),
            input.InstallmentCount, input.InitialPaymentBasisPoints, input.RepaymentFrequency, input.FirstPaymentTiming, input.GracePeriodDays,
            input.CreditValidityDays, input.IsRevolving, input.AllowsPartialCreditUsage, input.AllowsCombinedPayment, input.RequiresVerifiedKyc,
            input.RequiresOrganizationMembership, input.RequiresManualApproval, input.RiskPolicyVersionId, input.Restrictions ?? new([], [], [], [], []));
        var version = await service.DraftAsync(id, versionId, terms, Actor(user), ct);
        await audit.WriteAsync("Products", "ProductVersionDrafted", "ProductVersion", version.Id, actorId: Actor(user));
        return Version(version);
    }

    private static object Detail(Product p) => new { p.Id, p.Code, p.DisplayName, p.Description, p.ProductType, p.Segment, p.Status, p.ConcurrencyVersion, Versions = p.Versions.OrderBy(v => v.VersionNumber).Select(Version) };
    private static object Version(ProductVersion v) => new
    {
        v.Id, v.VersionNumber, v.Status, v.ApprovedAt, v.Terms.EffectiveFrom, v.Terms.EffectiveTo, v.Terms.RiskPolicyVersionId,
        MinimumCreditLimitRial = Text(v.Terms.MinimumCreditLimitRial), MaximumCreditLimitRial = Text(v.Terms.MaximumCreditLimitRial),
        MinimumPurchaseAmountRial = Text(v.Terms.MinimumPurchaseAmountRial), MaximumPurchaseAmountRial = Text(v.Terms.MaximumPurchaseAmountRial),
        v.Terms.InstallmentCount, v.Terms.InitialPaymentBasisPoints, v.Terms.RepaymentFrequency, v.Terms.FirstPaymentTiming, v.Terms.GracePeriodDays,
        v.Terms.CreditValidityDays, v.Terms.IsRevolving, v.Terms.AllowsPartialCreditUsage, v.Terms.AllowsCombinedPayment,
        v.Terms.RequiresVerifiedKyc, v.Terms.RequiresOrganizationMembership, v.Terms.RequiresManualApproval, v.Terms.Restrictions
    };
    private static string Text(long amount) => amount.ToString(CultureInfo.InvariantCulture);
    private static long Rial(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : throw new ProductError(400, "INVALID_RIAL_AMOUNT");
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private sealed record ProductInput(string Code, string DisplayName, string Description, string ProductType, string Segment);
    private sealed record PreviewInput(string PurchaseAmountRial, Guid? VersionId);
    private sealed record VersionInput(DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo,
        string MinimumCreditLimitRial, string MaximumCreditLimitRial, string MinimumPurchaseAmountRial, string MaximumPurchaseAmountRial,
        int InstallmentCount, int InitialPaymentBasisPoints, string RepaymentFrequency, string FirstPaymentTiming, int GracePeriodDays,
        int CreditValidityDays, bool IsRevolving, bool AllowsPartialCreditUsage, bool AllowsCombinedPayment, bool RequiresVerifiedKyc,
        bool RequiresOrganizationMembership, bool RequiresManualApproval, Guid RiskPolicyVersionId, ProductRestrictions? Restrictions);
}
