using System.Collections.Immutable;

namespace RY.Credit.Contracts;

public interface ICreditApplicationService
{
    Task<CreditApplicationView?> GetAsync(Guid applicationId, Guid customerId, CancellationToken ct = default);
}

public record CreditApplicationView(Guid Id, string ApplicationNumber, Guid CustomerId, Guid ProductId,
    Guid ProductVersionId, string ApplicationType, Guid? OrganizationId, Guid? EmployeeMembershipId, Guid? OrganizationProgramId,
    Guid? OrganizationContractId, string RequestedAmountRial, string? RecommendedAmountRial, string? MaximumEligibleAmountRial,
    string? ApprovedAmountRial, string Status, DateTimeOffset? SubmittedAtUtc, DateTimeOffset? TermsAcceptedAtUtc,
    string? CustomerVisibleMessage, long Version, Guid? FacilityId, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc,
    ImmutableArray<CreditApplicationStatusView> History, string Currency = "IRR", bool DevelopmentOnly = true)
{
    public bool RequiresMaximumEligibleAmount { get; init; }
}

public sealed record CreditApplicationStatusView(string Status, DateTimeOffset AtUtc, string? CustomerVisibleMessage);

public sealed class CreditApplicationException(string code, int status = 409) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
