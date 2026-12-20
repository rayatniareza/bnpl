using RY.DocumentImages;
using RY.Identity.Contracts;
using RY.Merchants.Domain;

namespace RY.Merchants.Application;

internal sealed partial class MerchantService
{
    public async Task<MembershipView[]> Memberships(CancellationToken ct)
    {
        Rules.Require(!actor.IsAdmin, "merchant.forbidden", 403);
        var result = new List<MembershipView>();
        foreach (var m in (await store.MembershipsAsync(actor.IdentityId, ct)).Where(x => x.Status == MembershipStatus.Active))
        {
            if (await store.FindAsync(m.MerchantId, ct) is not { Status: not MerchantStatus.Closed } business) continue;
            result.Add(new(m.MerchantId, business.MerchantNumber, business.Profile.DisplayName, m.Role.ToString(), m.BranchId,
                m.Status.ToString(), business.Status.ToString(), MerchantPermissions.Get(m.Role)));
        }
        return result.OrderBy(x => x.MerchantNumber).ToArray();
    }

    public async Task<UserView[]> Users(Guid? merchantId, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "users.read", false, ct);
        return (await store.ResourcesAsync<Membership>(s.Id, ct)).Select(UserView.From).ToArray();
    }

    public async Task<UserView> UserDetails(Guid? merchantId, Guid id, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "users.read", false, ct);
        return UserView.From(await Owned<Membership>(s, id, ct));
    }

    public async Task<UserView> SaveUser(Guid? merchantId, Guid? id, MembershipInput input, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "users.manage", true, ct);
        var memberships = await store.ResourcesAsync<Membership>(s.Id, ct);
        var role = Rules.EnumValue<MerchantRole>(input.Role, "role");
        if (input.BranchId is Guid branch) _ = await OwnedBranch(s, branch, ct);
        if (id is null)
        {
            Rules.Require(actor.IsAdmin || (role != MerchantRole.MerchantOwner && input.IdentityId is null), "merchant.forbidden", 403);
            Membership.ValidateScope(role, input.BranchId);
            var display = Rules.Optional(input.DisplayName, 120, "display_name");
            MerchantAccount account;
            if (input.IdentityId is Guid existing)
            {
                Rules.Require(input.Password is null && input.Username is null, "merchant.invalid_identity_assignment");
                account = await identity.FindAsync(existing, ct) ?? throw Missing();
                Rules.State(!account.Suspended, "merchant.identity_suspended");
                Rules.State(memberships.All(x => x.IdentityId != account.Id), "merchant.duplicate_membership");
            }
            else
            {
                var identityId = await identity.ProvisionAsync(input.Username, input.Password, ct);
                account = await identity.FindAsync(identityId, ct) ?? throw new InvalidOperationException("Provisioned account not found.");
            }
            var membership = new Membership(s.Id, account.Id, account.Username, display, role, input.BranchId, Now);
            store.Add(membership);
            await Write("user_provisioned", "merchant_membership", membership.Id, ct);
            return UserView.From(membership);
        }

        var member = memberships.SingleOrDefault(x => x.Id == id) ?? throw Missing();
        AuthorizeUserChange(member, role == MerchantRole.MerchantOwner);
        Rules.Version(input.Version, member.Version);
        _ = Rules.Reason(input.Reason);
        member.Change(role, input.BranchId, memberships.Any(x => x.Id != id && x.IsActiveOwner), Now);
        await Write("user_role_changed", "merchant_membership", member.Id, ct, true);
        return UserView.From(member);
    }

    private void AuthorizeUserChange(Membership target, bool grantsOwner = false) =>
        Rules.Require(actor.IsAdmin || (target.IdentityId != actor.IdentityId && target.Role != MerchantRole.MerchantOwner && !grantsOwner), "merchant.forbidden", 403);

    public async Task<UserView> ChangeUser(Guid? merchantId, Guid id, string action, Decision decision, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "users.manage", true, ct);
        var member = await Owned<Membership>(s, id, ct);
        AuthorizeUserChange(member);
        Rules.Version(decision.Version, member.Version);
        _ = Rules.Reason(decision.Reason);
        switch (action)
        {
            case "suspend":
                var others = await store.ResourcesAsync<Membership>(s.Id, ct);
                member.SetStatus(MembershipStatus.Suspended, others.Any(x => x.Id != id && x.IsActiveOwner), Now);
                break;
            case "activate": member.SetStatus(MembershipStatus.Active, false, Now); break;
            case "revoke-sessions":
                AdminOnly(actor);
                await identity.RevokeAsync(member.IdentityId, ct);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
        await Write("user_" + action.Replace('-', '_'), "merchant_membership", id, ct, true);
        return UserView.From(member);
    }

    public async Task<SessionView[]> UserSessions(Guid merchantId, Guid id, CancellationToken ct)
    {
        AdminOnly(actor);
        var s = await Resolve(merchantId, "", false, ct);
        return await identity.SessionsAsync((await Owned<Membership>(s, id, ct)).IdentityId, ct);
    }

    public async Task<UserView> ResetUserPassword(Guid merchantId, Guid id, MembershipInput input, CancellationToken ct)
    {
        AdminOnly(actor);
        var s = await Resolve(merchantId, "", true, ct);
        var member = await Owned<Membership>(s, id, ct);
        _ = Rules.Reason(input.Reason);
        await identity.ResetPasswordAsync(member.IdentityId, input.Password, ct);
        await Write("user_password_reset", "merchant_membership", id, ct, true);
        return UserView.From(member);
    }

    public async Task<DocumentView[]> Documents(Guid? merchantId, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "documents.read", false, ct);
        return (await store.ResourcesAsync<MerchantDocument>(s.Id, ct)).Select(DocumentView.From).ToArray();
    }

    public async Task<PrivateImage> Download(Guid? merchantId, Guid id, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "documents.read", false, ct);
        var d = await Owned<MerchantDocument>(s, id, ct);
        return new(await store.DocumentBytesAsync(d.Id, ct) ?? throw Missing(), d.ContentType);
    }

    public async Task<DocumentView> Upload(Guid? merchantId, string type, Stream stream, string contentType, string fileName, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "documents.upload", true, ct);
        var docType = Rules.EnumValue<DocumentType>(type, "document_type");
        RequireDevelopmentReview();
        var raw = await ReadLimited(stream, documentLimits.MaxBytes, ct);
        var canonicalType = DocumentImageValidator.Validate(raw, contentType, fileName);
        var versions = await store.ResourcesAsync<MerchantDocument>(s.Id, ct);
        var version = versions.Where(x => x.DocumentType == docType).Select(x => x.DocumentVersion).DefaultIfEmpty().Max();
        var document = new MerchantDocument(s.Id, docType, checked(version + 1), canonicalType, raw.Length, actor.IdentityId, Now);
        store.Add(document);
        store.AddDocumentBytes(document.Id, raw);
        await Write("document_uploaded", "merchant_document", document.Id, ct);
        return DocumentView.From(document);
    }

    private static async Task<byte[]> ReadLimited(Stream stream, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        while (await stream.ReadAsync(chunk, ct) is var length && length > 0)
        {
            Rules.Require(buffer.Length + length <= limit, "document.too_large", 413);
            buffer.Write(chunk, 0, length);
        }
        return buffer.ToArray();
    }

    public async Task<DocumentView> ReviewDocument(Guid merchantId, Guid id, bool approve, Decision decision, CancellationToken ct)
    {
        AdminOnly(actor);
        RequireDevelopmentReview();
        var s = await Resolve(merchantId, "", true, ct);
        var document = await Owned<MerchantDocument>(s, id, ct);
        Rules.Version(decision.Version, document.Version);
        if (!approve) _ = Rules.Reason(decision.Reason);
        document.Review(approve, actor.IdentityId, Now);
        if (approve && document.DocumentType == DocumentType.Logo)
        {
            var newest = (await store.ResourcesAsync<MerchantDocument>(s.Id, ct)).Where(x => x.DocumentType == DocumentType.Logo && x.ReviewStatus == Verification.Approved)
                .OrderByDescending(x => x.DocumentVersion).FirstOrDefault();
            if (newest is null || newest.DocumentVersion <= document.DocumentVersion) s.Merchant.SetLogo(document.Id, Now);
        }
        await Write(approve ? "document_approved" : "document_rejected", "merchant_document", id, ct, !approve);
        return DocumentView.From(document);
    }
}
