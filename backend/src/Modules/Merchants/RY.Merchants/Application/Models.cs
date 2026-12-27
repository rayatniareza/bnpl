using System.Globalization;
using RY.Merchants.Domain;

namespace RY.Merchants.Application;

internal sealed record MerchantPage<T>(T[] Items, int Total, int Page, int PageSize);
internal sealed record MerchantDirectoryItem(Guid Id, string DisplayName);
internal sealed record MerchantDirectoryPage(MerchantDirectoryItem[] Items, bool HasNext);
internal sealed record MerchantMetrics(int TotalMerchants, int ActiveMerchants, int TotalBranches, int TotalTerminals);
internal sealed record MerchantFilter(int Page, int PageSize, string? Search, MerchantStatus? Status, string? Sort, bool Ascending);
internal sealed record Decision(string? Reason = null, long? Version = null);
internal sealed record ProfileInput(string? LegalName, string? DisplayName, string? MerchantType, string? BusinessChannel,
    string? NationalIdentifier, string? RegistrationNumber, string? EconomicCode, Guid? BusinessCategoryId,
    string? RepresentativeName, string? RepresentativeMobile, string? ContactMobile, string? ContactPhone,
    string? Email, string? Website, string? Province, string? City, string? PostalCode, string? Address,
    long? Version, string? Reason);
internal sealed record BranchInput(string? BranchCode, string? BranchName, string? BranchType, string? ManagerName,
    string? Mobile, string? Phone, string? Province, string? City, string? Address, string? PostalCode, bool IsMainBranch, long? Version);
internal sealed record TerminalInput(Guid BranchId, string? TerminalName, string? TerminalType, string[]? AllowedOrigins, long? Version);
internal sealed record BankInput(string? AccountHolderName, string? BankName, string? Iban, string? AccountNumber, bool IsPrimary, string? Reason);
internal sealed record MembershipInput(Guid? IdentityId, string? Username, string? DisplayName, string? Password, string? Role, Guid? BranchId, long? Version, string? Reason);
internal sealed record CategoryInput(string? Code, string? Name, string? Description, Guid? ParentId, bool Active, int SortOrder, long? Version);
internal sealed record CommissionInput(int PercentageBasisPoints, string? FixedAmountRial, string? MinimumCommissionRial, string? MaximumCommissionRial)
{
    public Commission ToDomain() => new(PercentageBasisPoints, Rules.Rial(FixedAmountRial),
        MinimumCommissionRial is null ? null : Rules.Rial(MinimumCommissionRial), MaximumCommissionRial is null ? null : Rules.Rial(MaximumCommissionRial));
    public static CommissionInput From(Commission p) => new(p.PercentageBasisPoints, RialText.Of(p.FixedAmountRial), RialText.Of(p.MinimumCommissionRial), RialText.Of(p.MaximumCommissionRial));
}
internal sealed record SettlementInput(string? SettlementFrequency, int? SettlementDelayDays, string? SettlementDayOfWeek,
    int? SettlementDayOfMonth, string? MinimumSettlementAmountRial, Guid? SettlementAccountId, string? SettlementCalendarPolicy)
{
    public Settlement ToDomain() => new(Rules.EnumValue<SettlementFrequency>(SettlementFrequency, "settlement_frequency"), SettlementDelayDays,
        SettlementDayOfWeek is null ? null : Rules.EnumValue<DayOfWeek>(SettlementDayOfWeek, "settlement_day_of_week"), SettlementDayOfMonth,
        Rules.Rial(MinimumSettlementAmountRial), SettlementAccountId,
        SettlementCalendarPolicy is null ? CalendarPolicy.CalendarDays : Rules.EnumValue<CalendarPolicy>(SettlementCalendarPolicy, "settlement_calendar_policy"));
    public static SettlementInput From(Settlement s) => new(s.SettlementFrequency.ToString(), s.SettlementDelayDays, s.SettlementDayOfWeek?.ToString(),
        s.SettlementDayOfMonth, RialText.Of(s.MinimumSettlementAmountRial), s.SettlementAccountId, s.SettlementCalendarPolicy.ToString());
}
internal sealed record ContractInput(DateOnly EffectiveFrom, DateOnly? EffectiveTo, Guid? SignedDocumentId,
    CommissionInput? CommissionPolicy, SettlementInput? SettlementPolicy, long? Version);
internal sealed record PreviewInput(string? AmountRial, CommissionInput? CommissionPolicy);
internal sealed record PreviewView(string AmountRial, string CommissionRial, string MerchantNetRial, string Currency);
internal sealed record PrivateImage(byte[] Content, string ContentType);
internal sealed record RequestActor(Guid IdentityId, bool IsAdmin, bool CanReadSensitive, bool Development);
internal static class RialText
{
    public static string Of(long value) => value.ToString(CultureInfo.InvariantCulture);
    public static string? Of(long? value) => value?.ToString(CultureInfo.InvariantCulture);
}

internal sealed record MerchantView(Guid Id, string MerchantNumber, string LegalName, string DisplayName, string MerchantType,
    string BusinessChannel, string NationalIdentifier, string? RegistrationNumber, string? EconomicCode, Guid BusinessCategoryId,
    string RepresentativeName, string RepresentativeMobile, string? ContactMobile, string? ContactPhone, string? Email,
    string? Website, string Province, string City, string? PostalCode, string Address, Guid? LogoDocumentId, string Status,
    string VerificationStatus, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ActivatedAt, long Version)
{
    public static MerchantView From(Merchant m, bool sensitive)
    {
        var p = m.Profile;
        return new(m.Id, m.MerchantNumber, p.LegalName, p.DisplayName, p.MerchantType.ToString(), p.BusinessChannel.ToString(),
            sensitive ? p.NationalIdentifier : Rules.Mask(p.NationalIdentifier)!, sensitive ? p.RegistrationNumber : Rules.Mask(p.RegistrationNumber),
            sensitive ? p.EconomicCode : Rules.Mask(p.EconomicCode), p.BusinessCategoryId, p.RepresentativeName,
            sensitive ? p.RepresentativeMobile : Rules.Mask(p.RepresentativeMobile)!, p.ContactMobile, p.ContactPhone, p.Email, p.Website,
            p.Province, p.City, p.PostalCode, p.Address, m.LogoDocumentId, m.Status.ToString(), m.VerificationStatus.ToString(), m.CreatedAt, m.UpdatedAt, m.ActivatedAt, m.Version);
    }
}
internal sealed record BranchView(Guid Id, Guid MerchantId, string BranchCode, string BranchName, string BranchType, string? ManagerName,
    string? Mobile, string? Phone, string? Province, string? City, string? Address, string? PostalCode, bool IsMainBranch, string Status,
    bool Operational, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, long Version)
{
    public static BranchView From(Branch b, bool merchantOperational) => new(b.Id, b.MerchantId, b.Information.BranchCode,
        b.Information.BranchName, b.Information.BranchType.ToString(), b.Information.ManagerName, b.Information.Mobile,
        b.Information.Phone, b.Information.Province, b.Information.City, b.Information.Address, b.Information.PostalCode,
        b.IsMainBranch, b.Status.ToString(), merchantOperational && b.Status == ResourceStatus.Active, b.CreatedAt, b.UpdatedAt, b.Version);
}
internal sealed record TerminalView(Guid Id, Guid MerchantId, Guid BranchId, string TerminalNumber, string TerminalName, string TerminalType,
    string[] AllowedOrigins, string Status, bool Operational, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, long Version)
{
    public static TerminalView From(Terminal t, Branch? branch, bool operational) => new(t.Id, t.MerchantId, t.BranchId, t.TerminalNumber,
        t.TerminalName, t.TerminalType.ToString(), t.AllowedOrigins, t.Status.ToString(), branch is not null && t.Operational(branch, operational), t.CreatedAt, t.UpdatedAt, t.Version);
}
internal sealed record BankView(Guid Id, Guid MerchantId, string AccountHolderName, string BankName, string Iban,
    string? AccountNumber, bool IsPrimary, bool RequestedPrimary, string VerificationStatus, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? ReviewedAt, long Version)
{
    public static BankView From(BankAccount a, Guid? primaryId) => new(a.Id, a.MerchantId, a.AccountHolderName, a.BankName,
        Rules.Mask(a.Iban)!, Rules.Mask(a.AccountNumber), a.Id == primaryId, a.RequestedPrimary, a.VerificationStatus.ToString(),
        a.CreatedAt, a.UpdatedAt, a.ReviewedAt, a.Version);
}
internal sealed record AgreementView(Guid Id, Guid MerchantId, string ContractNumber, int ContractVersion, Guid? ReplacesContractId,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string Status, CommissionInput CommissionPolicy, SettlementInput SettlementPolicy,
    Guid? SignedDocumentId, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, DateOnly? OperationalFrom, DateOnly? EndedOn,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, long Version)
{
    public static AgreementView From(Agreement a) => new(a.Id, a.MerchantId, a.ContractNumber, a.ContractVersion, a.ReplacesContractId,
        a.Dates.EffectiveFrom, a.Dates.EffectiveTo, a.Status.ToString(), CommissionInput.From(a.CommissionPolicy), SettlementInput.From(a.SettlementPolicy),
        a.SignedDocumentId, a.ApprovedBy, a.ApprovedAt, a.OperationalFrom, a.EndedOn, a.CreatedAt, a.UpdatedAt, a.Version);
}
internal sealed record DocumentView(Guid Id, Guid MerchantId, string DocumentType, int Version, long ReviewVersion, string ReviewStatus,
    string ContentType, int SizeBytes, DateTimeOffset UploadedAt, DateTimeOffset? ReviewedAt)
{
    public static DocumentView From(MerchantDocument d) => new(d.Id, d.MerchantId, d.DocumentType.ToString(), d.DocumentVersion,
        d.Version, d.ReviewStatus.ToString(), d.ContentType, d.SizeBytes, d.CreatedAt, d.ReviewedAt);
}
internal sealed record UserView(Guid Id, Guid MerchantId, Guid IdentityId, string? Username, string? DisplayName, string Role, Guid? BranchId, string Status, long Version)
{
    public static UserView From(Membership m) => new(m.Id, m.MerchantId, m.IdentityId, m.Username, m.DisplayName, m.Role.ToString(), m.BranchId, m.Status.ToString(), m.Version);
}
internal sealed record MembershipView(Guid MerchantId, string MerchantNumber, string DisplayName, string Role, Guid? BranchId, string Status,
    string MerchantStatus, string[] Permissions);
internal sealed record CategoryView(Guid Id, string Code, string Name, string? Description, Guid? ParentId, bool Active, int SortOrder, long Version)
{
    public static CategoryView From(Category c) => new(c.Id, c.Code, c.Name, c.Description, c.ParentId, c.Active, c.SortOrder, c.Version);
}
