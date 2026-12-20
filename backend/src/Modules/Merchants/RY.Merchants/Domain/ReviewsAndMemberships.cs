namespace RY.Merchants.Domain;

internal sealed class BankAccount : MerchantResource
{
    private BankAccount() { }
    public BankAccount(Guid merchantId, string holder, string bank, string iban, string? number, bool requestPrimary, Guid requestedBy, DateTimeOffset now)
    {
        Init(merchantId, now); AccountHolderName = holder; BankName = bank; Iban = Rules.Iban(iban);
        AccountNumber = number; RequestedPrimary = requestPrimary; RequestedBy = requestedBy;
    }

    public string AccountHolderName { get; private set; } = null!;
    public string BankName { get; private set; } = null!;
    public string Iban { get; private set; } = null!;
    public string? AccountNumber { get; private set; }
    public Verification VerificationStatus { get; private set; }
    public bool RequestedPrimary { get; private set; }
    public Guid RequestedBy { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    public void Review(bool approved, Guid actor, DateTimeOffset now)
    {
        Rules.State(VerificationStatus == Verification.Pending, "merchant.invalid_transition");
        VerificationStatus = approved ? Verification.Approved : Verification.Rejected;
        ReviewedBy = actor; ReviewedAt = now; Touch(now);
    }
}

internal enum DocumentType { BusinessLicense, RegistrationDocument, RepresentativeIdentityDocument, MerchantAgreement, SettlementAccountEvidence, Logo }

internal sealed class MerchantDocument : MerchantResource
{
    private MerchantDocument() { }
    public MerchantDocument(Guid merchantId, DocumentType type, int version, string mime, int size, Guid uploader, DateTimeOffset now)
    {
        Init(merchantId, now); DocumentType = type; DocumentVersion = version; ContentType = mime; SizeBytes = size; UploadedBy = uploader;
    }

    public DocumentType DocumentType { get; private set; }
    public int DocumentVersion { get; private set; }
    public string ContentType { get; private set; } = null!;
    public int SizeBytes { get; private set; }
    public Verification ReviewStatus { get; private set; }
    public Guid UploadedBy { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    public void Review(bool approved, Guid actor, DateTimeOffset now)
    {
        Rules.State(ReviewStatus == Verification.Pending, "merchant.invalid_transition");
        ReviewStatus = approved ? Verification.Approved : Verification.Rejected; ReviewedBy = actor; ReviewedAt = now; Touch(now);
    }
}

internal sealed class Category
{
    private Category() { }
    public Category(Guid id, string code, string name, string? description, Guid? parentId, bool active, int sortOrder)
    {
        Id = id; Code = code; Edit(name, description, parentId, active, sortOrder);
    }
    public Guid Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public Guid? ParentId { get; private set; }
    public bool Active { get; private set; }
    public int SortOrder { get; private set; }
    public long Version { get; private set; }
    public void Edit(string name, string? description, Guid? parentId, bool active, int sortOrder)
    {
        Rules.Require(sortOrder is >= 0 and <= 10000, "merchant.invalid_sort_order");
        Name = name; Description = description; ParentId = parentId; Active = active; SortOrder = sortOrder;
        Version = checked(Version + 1);
    }
}

internal enum MerchantRole { MerchantOwner, MerchantManager, BranchManager, Cashier, MerchantAccountant, MerchantViewer }
internal enum MembershipStatus { Active, Suspended }

internal sealed class Membership : MerchantResource
{
    private Membership() { }
    public Membership(Guid merchantId, Guid identityId, string? username, string? displayName, MerchantRole role, Guid? branchId, DateTimeOffset now)
    {
        Init(merchantId, now); IdentityId = identityId; Username = username; DisplayName = displayName; Assign(role, branchId);
    }

    public Guid IdentityId { get; private set; }
    public string? Username { get; private set; }
    public string? DisplayName { get; private set; }
    public MerchantRole Role { get; private set; }
    public Guid? BranchId { get; private set; }
    public MembershipStatus Status { get; private set; }
    public bool IsActiveOwner => Role == MerchantRole.MerchantOwner && Status == MembershipStatus.Active;

    private void Assign(MerchantRole role, Guid? branchId)
    {
        ValidateScope(role, branchId);
        Role = role; BranchId = branchId;
    }

    public static void ValidateScope(MerchantRole role, Guid? branchId)
    {
        Rules.Require(role switch
        {
            MerchantRole.BranchManager or MerchantRole.Cashier => branchId is not null,
            MerchantRole.MerchantViewer => true,
            _ => branchId is null
        }, "merchant.invalid_role_scope");
    }

    public void Change(MerchantRole role, Guid? branchId, bool otherOwner, DateTimeOffset now)
    {
        Rules.State(!IsActiveOwner || role == MerchantRole.MerchantOwner || otherOwner, "merchant.final_owner");
        Assign(role, branchId); Touch(now);
    }

    public void SetStatus(MembershipStatus status, bool otherOwner, DateTimeOffset now)
    {
        Rules.State(status != Status, "merchant.invalid_transition");
        Rules.State(status != MembershipStatus.Suspended || !IsActiveOwner || otherOwner, "merchant.final_owner");
        Status = status; Touch(now);
    }

    public bool AllowsBranch(Guid branchId) => BranchId is null || BranchId == branchId;
}

internal static class MerchantPermissions
{
    private static readonly string[] All = ["profile.read", "profile.update", "branches.read", "branches.manage", "terminals.read", "terminals.manage",
        "contracts.read", "accounts.read", "accounts.request_change", "users.read", "users.manage", "documents.read", "documents.upload"];

    private static readonly IReadOnlyDictionary<MerchantRole, string[]> Matrix = new Dictionary<MerchantRole, string[]>
    {
        [MerchantRole.MerchantOwner] = All,
        [MerchantRole.MerchantManager] = ["profile.read", "profile.update", "branches.read", "branches.manage", "terminals.read", "terminals.manage", "contracts.read", "users.read", "documents.read", "documents.upload"],
        [MerchantRole.BranchManager] = ["profile.read", "branches.read", "branches.manage", "terminals.read", "terminals.manage"],
        [MerchantRole.Cashier] = ["profile.read", "branches.read", "terminals.read"],
        [MerchantRole.MerchantAccountant] = ["profile.read", "contracts.read", "accounts.read", "accounts.request_change"],
        [MerchantRole.MerchantViewer] = ["profile.read", "branches.read", "terminals.read"]
    };

    public static bool Allows(MerchantRole role, string permission) => Matrix[role].Contains(permission, StringComparer.Ordinal);
    public static string[] Get(MerchantRole role) => Matrix[role].Select(x => "merchant." + x).ToArray();
}
