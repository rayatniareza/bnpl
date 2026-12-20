namespace RY.Merchants.Domain;

internal enum MerchantType { Individual, LegalEntity }
internal enum BusinessChannel { Online, Physical, Hybrid }
internal enum MerchantStatus { Draft, PendingReview, Active, Suspended, Rejected, Closed }
internal enum Verification { Pending, Approved, Rejected }
internal enum BranchType { Physical, Online }
internal enum TerminalType { OnlineGateway, PhysicalPOS, QR, PaymentLink, API }
internal enum ResourceStatus { Draft, Active, Suspended }

internal sealed record BusinessProfile(string LegalName, string DisplayName, MerchantType MerchantType,
    BusinessChannel BusinessChannel, string NationalIdentifier, string? RegistrationNumber, string? EconomicCode,
    Guid BusinessCategoryId, string RepresentativeName, string RepresentativeMobile, string? ContactMobile,
    string? ContactPhone, string? Email, string? Website, string Province, string City, string? PostalCode, string Address);

internal sealed class Merchant
{
    private Merchant() { }

    public Merchant(string merchantNumber, BusinessProfile profile, DateTimeOffset now)
    {
        Id = Guid.NewGuid(); MerchantNumber = merchantNumber; Profile = profile; CreatedAt = UpdatedAt = now;
    }

    public Guid Id { get; private set; }
    public string MerchantNumber { get; private set; } = null!;
    public BusinessProfile Profile { get; private set; } = null!;
    public Guid? LogoDocumentId { get; private set; }
    public Guid? PrimaryBankAccountId { get; private set; }
    public MerchantStatus Status { get; private set; }
    public Verification VerificationStatus { get; private set; }
    public Guid? VerifiedBy { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ActivatedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; } = 1;

    public void Touch(DateTimeOffset now) { UpdatedAt = now; Version = checked(Version + 1); }

    public void Edit(BusinessProfile next, bool sensitive, DateTimeOffset now)
    {
        Rules.State(Status != MerchantStatus.Closed, "merchant.closed");
        if (sensitive)
        {
            Rules.State(Status is not MerchantStatus.Active and not MerchantStatus.Suspended, "merchant.identity_locked");
            VerificationStatus = Verification.Pending; VerifiedBy = null; VerifiedAt = null;
            if (Status == MerchantStatus.Rejected) Status = MerchantStatus.Draft;
        }
        Profile = next; Touch(now);
    }

    public void SetLogo(Guid documentId, DateTimeOffset now) { LogoDocumentId = documentId; Touch(now); }
    public void SetPrimary(BankAccount account, DateTimeOffset now)
    {
        Rules.State(account.MerchantId == Id && account.VerificationStatus == Verification.Approved, "merchant.account_not_approved");
        PrimaryBankAccountId = account.Id; Touch(now);
    }

    public void Submit(DateTimeOffset now)
    {
        Rules.State(Status is MerchantStatus.Draft or MerchantStatus.Rejected, "merchant.invalid_transition");
        Status = MerchantStatus.PendingReview; VerificationStatus = Verification.Pending; VerifiedBy = null; VerifiedAt = null; Touch(now);
    }

    public void Verify(Guid actor, DateTimeOffset now)
    {
        Rules.State(Status == MerchantStatus.PendingReview, "merchant.invalid_transition");
        VerificationStatus = Verification.Approved; VerifiedBy = actor; VerifiedAt = now; Touch(now);
    }

    public void Activate(bool reactivation, bool prerequisitesMet, Guid actor, DateTimeOffset now)
    {
        Rules.State(Status == (reactivation ? MerchantStatus.Suspended : MerchantStatus.PendingReview), "merchant.invalid_transition");
        Rules.State(VerificationStatus == Verification.Approved && prerequisitesMet, "merchant.activation_prerequisites");
        Status = MerchantStatus.Active; ApprovedBy = actor; ActivatedAt ??= now; Touch(now);
    }

    public void Reject(DateTimeOffset now)
    {
        Rules.State(Status == MerchantStatus.PendingReview, "merchant.invalid_transition");
        Status = MerchantStatus.Rejected; VerificationStatus = Verification.Rejected; Touch(now);
    }

    public void Suspend(DateTimeOffset now)
    {
        Rules.State(Status == MerchantStatus.Active, "merchant.invalid_transition");
        Status = MerchantStatus.Suspended; Touch(now);
    }

    public bool RequiresMainBranch => Profile.BusinessChannel is BusinessChannel.Physical or BusinessChannel.Hybrid;
}

internal abstract class MerchantResource
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
    public Guid MerchantId { get; protected set; }
    public DateTimeOffset CreatedAt { get; protected set; }
    public DateTimeOffset UpdatedAt { get; protected set; }
    public long Version { get; protected set; } = 1;

    protected void Init(Guid merchantId, DateTimeOffset now) { MerchantId = merchantId; CreatedAt = UpdatedAt = now; }
    protected void Touch(DateTimeOffset now) { UpdatedAt = now; Version = checked(Version + 1); }
}

internal sealed record BranchInformation(string BranchCode, string BranchName, BranchType BranchType,
    string? ManagerName, string? Mobile, string? Phone, string? Province, string? City, string? Address, string? PostalCode);

internal sealed class Branch : MerchantResource
{
    private Branch() { }
    public Branch(Guid merchantId, BranchInformation information, bool main, DateTimeOffset now)
    {
        Init(merchantId, now); Information = information; IsMainBranch = main;
    }

    public BranchInformation Information { get; private set; } = null!;
    public bool IsMainBranch { get; private set; }
    public ResourceStatus Status { get; private set; }

    public void Edit(BranchInformation information, bool main, DateTimeOffset now)
    {
        Information = information; IsMainBranch = main; Touch(now);
    }

    public void SetStatus(ResourceStatus status, DateTimeOffset now)
    {
        Rules.State(status != Status, "merchant.invalid_transition");
        Status = status; Touch(now);
    }

    public static bool MainReady(IEnumerable<Branch> branches, Merchant merchant) => !merchant.RequiresMainBranch ||
        branches.Count(x => x.MerchantId == merchant.Id && x.IsMainBranch && x.Status == ResourceStatus.Active && x.Information.BranchType == BranchType.Physical) == 1;
}

internal sealed class Terminal : MerchantResource
{
    private Terminal() { }
    public Terminal(Guid merchantId, string number, Guid branchId, string name, TerminalType type, string[] origins, DateTimeOffset now)
    {
        Init(merchantId, now); TerminalNumber = number; BranchId = branchId; TerminalName = name; TerminalType = type; AllowedOrigins = origins;
    }

    public Guid BranchId { get; private set; }
    public string TerminalNumber { get; private set; } = null!;
    public string TerminalName { get; private set; } = null!;
    public TerminalType TerminalType { get; private set; }
    public string[] AllowedOrigins { get; private set; } = [];
    public ResourceStatus Status { get; private set; }

    public void Edit(Guid branchId, string name, TerminalType type, string[] origins, DateTimeOffset now)
    {
        Rules.State(Status != ResourceStatus.Active || (BranchId == branchId && TerminalType == type), "merchant.terminal_suspend_first");
        BranchId = branchId; TerminalName = name; TerminalType = type; AllowedOrigins = origins; Touch(now);
    }

    public void SetStatus(ResourceStatus status, Branch branch, bool merchantOperational, DateTimeOffset now)
    {
        Rules.State(status != Status, "merchant.invalid_transition");
        Rules.State(status != ResourceStatus.Active || (merchantOperational && BranchReady(branch)), "merchant.terminal_prerequisites");
        Status = status; Touch(now);
    }

    private bool BranchReady(Branch branch) => branch.Id == BranchId && branch.MerchantId == MerchantId && branch.Status == ResourceStatus.Active &&
        (TerminalType != TerminalType.PhysicalPOS || branch.Information.BranchType == BranchType.Physical);

    public bool Operational(Branch branch, bool merchantOperational) => merchantOperational && Status == ResourceStatus.Active && BranchReady(branch);
}
