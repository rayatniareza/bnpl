using RY.Audit.Contracts;
using RY.Identity.Contracts;
using RY.Merchants.Domain;
using RY.SharedKernel;

namespace RY.Merchants.Application;

internal sealed partial class MerchantService(IMerchantsStore store, IAuditWriter audit, IMerchantAccess identity,
    RequestActor actor, TimeProvider clock, DocumentLimits documentLimits)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private DateOnly Today => BusinessDates.From(Now);

    private sealed record Scope(Merchant Merchant, Membership? Membership)
    {
        public Guid Id => Merchant.Id;
        public bool AllowsBranch(Guid branchId) => Membership?.AllowsBranch(branchId) != false;
        public bool AllBranches => Membership?.BranchId is null;
    }

    private static MerchantRule Missing() => new("merchant.not_found", 404);
    private static void AdminOnly(RequestActor actor) => Rules.Require(actor.IsAdmin, "merchant.forbidden", 403);

    private async Task<Scope> Resolve(Guid? merchantId, string permission, bool write, CancellationToken ct)
    {
        Membership? member = null;
        if (!actor.IsAdmin)
        {
            var available = (await store.MembershipsAsync(actor.IdentityId, ct)).Where(x => x.Status == MembershipStatus.Active).ToArray();
            if (merchantId is null)
            {
                if (available.Length == 0) throw Missing();
                Rules.State(available.Length == 1, "merchant.selection_required");
                merchantId = available[0].MerchantId;
            }
            if (available.All(x => x.MerchantId != merchantId)) throw Missing();
        }
        if (merchantId is not Guid id) throw Missing();
        if (write) await store.LockAsync(id.ToString("D"), ct);
        if (!actor.IsAdmin)
        {
            // Re-read after the write lock; the prior query was only for selection.
            member = (await store.MembershipsAsync(actor.IdentityId, ct)).SingleOrDefault(x => x.MerchantId == id && x.Status == MembershipStatus.Active) ?? throw Missing();
            Rules.Require(MerchantPermissions.Allows(member.Role, permission), "merchant.forbidden", 403);
        }
        var merchant = await store.FindAsync(id, ct) ?? throw Missing();
        if (merchant.Status == MerchantStatus.Closed) throw Missing();
        if (write && !actor.IsAdmin)
            Rules.State(merchant.Status != MerchantStatus.Suspended, "merchant.suspended");
        return new(merchant, member);
    }

    private async Task<T> Owned<T>(Scope scope, Guid id, CancellationToken ct) where T : MerchantResource =>
        await store.ResourceAsync<T>(scope.Id, id, ct) ?? throw Missing();

    private async Task<Branch> OwnedBranch(Scope scope, Guid id, CancellationToken ct)
    {
        if (!scope.AllowsBranch(id)) throw Missing();
        return await Owned<Branch>(scope, id, ct);
    }

    private async Task Write(string action, string type, Guid targetId, CancellationToken ct, bool reason = false)
    {
        await store.SaveAsync(ct);
        await audit.WriteAsync("Merchants", "merchants." + action, type, targetId,
            reasonCode: reason ? "administrative_reason_supplied" : null, actorId: actor.IdentityId);
    }

    private bool DevelopmentReview => actor.Development;
    private void RequireDevelopmentReview() => Rules.Require(DevelopmentReview, "merchant.verification_unavailable", 409);

    public async Task<MerchantPage<MerchantView>> Search(int? page, int? pageSize, string? search, string? status, string? sort, string? direction, CancellationToken ct)
    {
        AdminOnly(actor);
        Rules.Require(sort is null or "createdAt" or "merchantNumber" or "displayName" or "status", "merchant.invalid_sort");
        Rules.Require(direction is null or "asc" or "desc", "merchant.invalid_direction");
        var result = await store.SearchAsync(new(Math.Clamp(page ?? 1, 1, 100000), Math.Clamp(pageSize ?? 20, 1, 100),
            Rules.Optional(search, 120, "search"), status is null ? null : Rules.EnumValue<MerchantStatus>(status, "status"), sort, direction == "asc"), ct);
        return new(result.Items.Select(x => MerchantView.From(x, false)).ToArray(), result.Total, result.Page, result.PageSize);
    }

    public Task<MerchantMetrics> Metrics(CancellationToken ct) { AdminOnly(actor); return store.MetricsAsync(ct); }

    public async Task<MerchantDirectoryPage> Directory(int? page, CancellationToken ct)
    {
        var date = Today;
        var candidates = await store.SearchAsync(new(Math.Clamp(page ?? 1, 1, 100000), 20,
            null, MerchantStatus.Active, "merchantNumber", false), ct);
        var items = new List<MerchantDirectoryItem>();
        foreach (var merchant in candidates.Items)
        {
            if (!await OperationalRules.IsOperational(store, merchant, date, ct)) continue;
            var branches = (await store.ResourcesAsync<Branch>(merchant.Id, ct)).ToDictionary(branch => branch.Id);
            var terminals = await store.ResourcesAsync<Terminal>(merchant.Id, ct);
            if (terminals.Any(t => branches.TryGetValue(t.BranchId, out var branch) && t.Operational(branch, true)))
                items.Add(new(merchant.Id, merchant.Profile.DisplayName));
        }
        return new(items.ToArray(), candidates.Page * candidates.PageSize < candidates.Total);
    }

    public async Task<MerchantView> Profile(Guid? id, bool sensitive, CancellationToken ct)
    {
        var scope = await Resolve(id, "profile.read", false, ct);
        Rules.Require(!sensitive || actor.IsAdmin && actor.CanReadSensitive, "merchant.forbidden", 403);
        if (sensitive) await audit.WriteAsync("Merchants", "merchants.sensitive_read", "merchant", scope.Id, actorId: actor.IdentityId);
        return MerchantView.From(scope.Merchant, sensitive);
    }

    public async Task<MerchantView> Create(ProfileInput input, CancellationToken ct)
    {
        AdminOnly(actor);
        var profile = Normalize(input, null);
        await ValidateProfile(profile, null, ct);
        var merchant = new Merchant(await store.NextNumberAsync("merchant", ct), profile, Now);
        store.Add(merchant);
        await Write("created", "merchant", merchant.Id, ct);
        return MerchantView.From(merchant, false);
    }

    public async Task<MerchantView> EditProfile(Guid? id, ProfileInput input, CancellationToken ct)
    {
        var scope = await Resolve(id, "profile.update", true, ct);
        var merchant = scope.Merchant;
        Rules.Version(input.Version, merchant.Version);
        if (!actor.IsAdmin)
            Rules.Require(input.LegalName is null && input.MerchantType is null && input.BusinessChannel is null && input.NationalIdentifier is null &&
                input.RegistrationNumber is null && input.EconomicCode is null && input.BusinessCategoryId is null && input.RepresentativeName is null && input.RepresentativeMobile is null,
                "merchant.forbidden", 403);
        var old = merchant.Profile;
        var profile = Normalize(input, old);
        var sensitive = old.LegalName != profile.LegalName || old.MerchantType != profile.MerchantType || old.NationalIdentifier != profile.NationalIdentifier ||
            old.RegistrationNumber != profile.RegistrationNumber || old.EconomicCode != profile.EconomicCode || old.RepresentativeName != profile.RepresentativeName ||
            old.RepresentativeMobile != profile.RepresentativeMobile || old.BusinessChannel != profile.BusinessChannel || old.BusinessCategoryId != profile.BusinessCategoryId;
        if (sensitive)
        {
            _ = Rules.Reason(input.Reason);
            await ValidateProfile(profile, merchant.Id, ct);
        }
        merchant.Edit(profile, sensitive, Now);
        await Write("profile_updated", "merchant", merchant.Id, ct, sensitive);
        return MerchantView.From(merchant, false);
    }

    private async Task ValidateProfile(BusinessProfile profile, Guid? id, CancellationToken ct)
    {
        await store.LockAsync("categories", ct);
        var category = (await store.CategoriesAsync(ct)).SingleOrDefault(c => c.Id == profile.BusinessCategoryId);
        Rules.Require(category?.Active == true, "merchant.invalid_category");
        await store.LockAsync("national_identifier:" + profile.NationalIdentifier, ct);
        Rules.State(!await store.IdentifierTakenAsync(profile.NationalIdentifier, id, ct), "merchant.duplicate_identifier");
    }

    private static BusinessProfile Normalize(ProfileInput p, BusinessProfile? old)
    {
        var type = p.MerchantType is null && old is not null ? old.MerchantType : Rules.EnumValue<MerchantType>(p.MerchantType, "merchant_type");
        var identifier = p.NationalIdentifier;
        if (old is not null && (identifier is null || identifier == Rules.Mask(old.NationalIdentifier))) identifier = old.NationalIdentifier;
        var registration = p.RegistrationNumber;
        var economic = p.EconomicCode;
        var representativeMobile = p.RepresentativeMobile;
        if (old is not null)
        {
            if (registration is null || registration == Rules.Mask(old.RegistrationNumber)) registration = old.RegistrationNumber;
            if (economic is null || economic == Rules.Mask(old.EconomicCode)) economic = old.EconomicCode;
            if (representativeMobile is null || representativeMobile == Rules.Mask(old.RepresentativeMobile)) representativeMobile = old.RepresentativeMobile;
        }
        var category = p.BusinessCategoryId ?? old?.BusinessCategoryId;
        Rules.Require(category is not null && category != Guid.Empty, "merchant.invalid_category");
        return new(Rules.Text(p.LegalName ?? old?.LegalName, 200, "legal_name"), Rules.Text(p.DisplayName ?? old?.DisplayName, 160, "display_name"), type,
            p.BusinessChannel is null && old is not null ? old.BusinessChannel : Rules.EnumValue<BusinessChannel>(p.BusinessChannel, "business_channel"),
            Rules.Identifier(identifier, type), type == MerchantType.LegalEntity ? Rules.Text(registration, 32, "registration_number") : Rules.Optional(registration, 32, "registration_number"),
            Rules.Optional(economic, 32, "economic_code"), category!.Value,
            Rules.Text(p.RepresentativeName ?? old?.RepresentativeName, 120, "representative_name"), Rules.Mobile(representativeMobile) ?? throw new MerchantRule("merchant.invalid_mobile"),
            Rules.Mobile(p.ContactMobile ?? old?.ContactMobile), Rules.Optional(p.ContactPhone ?? old?.ContactPhone, 32, "contact_phone"),
            Rules.Email(p.Email ?? old?.Email), Rules.Website(p.Website ?? old?.Website), Rules.Text(p.Province ?? old?.Province, 80, "province"),
            Rules.Text(p.City ?? old?.City, 80, "city"), Rules.PostalCode(p.PostalCode ?? old?.PostalCode), Rules.Text(p.Address ?? old?.Address, 500, "address"));
    }

    public async Task<MerchantView> Lifecycle(Guid merchantId, string action, Decision decision, CancellationToken ct)
    {
        AdminOnly(actor);
        var s = await Resolve(merchantId, "", true, ct);
        var merchant = s.Merchant;
        Rules.Version(decision.Version, merchant.Version);
        var reason = action is "reject" or "suspend" or "reactivate";
        if (reason) _ = Rules.Reason(decision.Reason);
        switch (action)
        {
            case "submit": merchant.Submit(Now); break;
            case "verify":
                RequireDevelopmentReview();
                var documents = await store.ResourcesAsync<MerchantDocument>(merchant.Id, ct);
                var type = merchant.Profile.MerchantType == MerchantType.Individual ? DocumentType.BusinessLicense : DocumentType.RegistrationDocument;
                Rules.State(HasApprovedDocument(documents, type) && HasApprovedDocument(documents, DocumentType.RepresentativeIdentityDocument), "merchant.verification_documents_required");
                merchant.Verify(actor.IdentityId, Now);
                break;
            case "activate": case "reactivate":
                merchant.Activate(action == "reactivate", await OperationalRules.Prerequisites(store, merchant, Today, ct), actor.IdentityId, Now);
                break;
            case "reject": merchant.Reject(Now); break;
            case "suspend": merchant.Suspend(Now); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
        await Write(action, "merchant", merchant.Id, ct, reason);
        return MerchantView.From(merchant, false);
    }

    private static bool HasApprovedDocument(IEnumerable<MerchantDocument> docs, DocumentType type) =>
        docs.Where(x => x.DocumentType == type).OrderByDescending(x => x.DocumentVersion).FirstOrDefault()?.ReviewStatus == Verification.Approved;

    public async Task<CategoryView[]> Categories(CancellationToken ct)
    {
        AdminOnly(actor);
        return (await store.CategoriesAsync(ct)).Select(CategoryView.From).ToArray();
    }

    public async Task<CategoryView> SaveCategory(Guid? id, CategoryInput input, CancellationToken ct)
    {
        AdminOnly(actor);
        await store.LockAsync("categories", ct);
        var categories = await store.CategoriesAsync(ct);
        var code = Rules.Code(input.Code, "category_code");
        var name = Rules.Text(input.Name, 120, "category_name");
        var description = Rules.Optional(input.Description, 500, "description");
        var parent = input.ParentId;
        while (parent is Guid parentId)
        {
            Rules.Require(parentId != id, "merchant.category_cycle");
            parent = (categories.SingleOrDefault(x => x.Id == parentId) ?? throw Missing()).ParentId;
        }
        Category category;
        if (id is null)
        {
            Rules.State(categories.All(x => x.Code != code), "merchant.duplicate_category");
            category = new(Guid.NewGuid(), code, name, description, input.ParentId, input.Active, input.SortOrder);
            store.Add(category);
        }
        else
        {
            category = categories.SingleOrDefault(x => x.Id == id) ?? throw Missing();
            Rules.Version(input.Version, category.Version);
            Rules.State(category.Code == code, "merchant.category_code_immutable");
            category.Edit(name, description, input.ParentId, input.Active, input.SortOrder);
        }
        await Write("category_saved", "merchant_category", category.Id, ct);
        return CategoryView.From(category);
    }

    public PreviewView Preview(PreviewInput input)
    {
        AdminOnly(actor);
        var amount = new Money(Rules.Rial(input.AmountRial));
        var (fee, net) = (input.CommissionPolicy ?? throw new MerchantRule("merchant.invalid_commission")).ToDomain().Calculate(amount);
        return new(RialText.Of(amount.AmountRial), RialText.Of(fee.AmountRial), RialText.Of(net.AmountRial), amount.Currency);
    }
}

internal sealed record DocumentLimits(int MaxBytes);

internal static class BusinessDates
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    public static DateOnly From(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Tehran).DateTime);
}

internal static class OperationalRules
{
    public static async Task<bool> Prerequisites(IMerchantsStore store, Merchant m, DateOnly date, CancellationToken ct)
    {
        if (m.PrimaryBankAccountId is not { } account || (await store.ResourceAsync<BankAccount>(m.Id, account, ct))?.VerificationStatus != Verification.Approved)
            return false;
        var agreement = await Applicable(store, m.Id, date, ct);
        if (agreement is null || (agreement.SettlementPolicy.SettlementAccountId is Guid specific &&
            (await store.ResourceAsync<BankAccount>(m.Id, specific, ct))?.VerificationStatus != Verification.Approved)) return false;
        return !m.RequiresMainBranch || Branch.MainReady(await store.ResourcesAsync<Branch>(m.Id, ct), m);
    }

    public static Task<Agreement?> Applicable(IMerchantsStore store, Guid merchantId, DateOnly date, CancellationToken ct) => ApplicableCore(store, merchantId, date, ct);
    private static async Task<Agreement?> ApplicableCore(IMerchantsStore store, Guid merchantId, DateOnly date, CancellationToken ct) =>
        (await store.ResourcesAsync<Agreement>(merchantId, ct)).SingleOrDefault(x => x.Applicable(date));

    public static Task<bool> IsOperational(IMerchantsStore store, Merchant m, DateOnly date, CancellationToken ct) =>
        m.Status == MerchantStatus.Active && m.VerificationStatus == Verification.Approved ? Prerequisites(store, m, date, ct) : Task.FromResult(false);
}
