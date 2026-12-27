using RY.Credit.Contracts;

namespace RY.Credit.Domain;

internal enum CreditApplicationType { Individual, Corporate }
internal enum CreditApplicationStatus
{
    Draft, Submitted, Assessing, PendingReview, InformationRequested, Approved, Activated, Rejected, Cancelled, Expired
}

internal sealed record ApplicationSelection(Guid ProductId, Guid ProductVersionId, CreditApplicationType Type,
    Guid? OrganizationId, Guid? MembershipId, Guid? ProgramId, long AmountRial);

internal sealed class CreditApplication
{
    private CreditApplication() { }

    public CreditApplication(string number, Guid customerId, ApplicationSelection selection, Guid actor, DateTimeOffset now,
        bool requiresMaximumEligibleAmount = false)
    {
        ApplicationNumber = number;
        CustomerId = customerId;
        CreatedAtUtc = now;
        RequiresMaximumEligibleAmount = requiresMaximumEligibleAmount;
        SetTerms(selection);
        Record(CreditApplicationStatus.Draft, "draft_created", actor, now);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string ApplicationNumber { get; private set; } = null!;
    public Guid CustomerId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid ProductVersionId { get; private set; }
    public CreditApplicationType Type { get; private set; }
    public Guid ScopeOrganizationId { get; private set; }
    public Guid? OrganizationId => ScopeOrganizationId == Guid.Empty ? null : ScopeOrganizationId;
    public Guid? EmployeeMembershipId { get; private set; }
    public Guid? OrganizationProgramId { get; private set; }
    public Guid? OrganizationContractId { get; private set; }
    public long RequestedAmountRial { get; private set; }
    public bool RequiresMaximumEligibleAmount { get; private set; }
    public long? RecommendedAmountRial { get; private set; }
    public long? MaximumEligibleAmountRial { get; private set; }
    public long? ApprovedAmountRial { get; private set; }
    public Guid? RiskAssessmentId { get; private set; }
    public Guid? RiskPolicyVersionId { get; private set; }
    public CreditApplicationStatus Status { get; private set; }
    public DateTimeOffset? TermsAcceptedAtUtc { get; private set; }
    public DateTimeOffset? SubmittedAtUtc { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAtUtc { get; private set; }
    public string? ReasonCode { get; private set; }
    public string? CustomerVisibleMessage { get; private set; }
    public string? InternalNotes { get; private set; }
    public Guid? FacilityId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public long Version { get; private set; }
    public List<ApplicationHistory> History { get; } = [];

    public ApplicationSelection Selection() => new(ProductId, ProductVersionId, Type, OrganizationId,
        EmployeeMembershipId, OrganizationProgramId, RequestedAmountRial);

    public void Expect(long version, params CreditApplicationStatus[] statuses)
    {
        if (version != Version) throw new CreditApplicationException("credit.application_version_conflict");
        if (!statuses.Contains(Status)) throw new CreditApplicationException("credit.application_invalid_transition");
    }

    public void Edit(long version, ApplicationSelection selection, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.Draft);
        if (RequiresMaximumEligibleAmount && selection != (Selection() with { AmountRial = selection.AmountRial }))
            throw new CreditApplicationException("credit.application_selection_locked");
        SetTerms(selection);
        Record(Status, "draft_updated", actor, now);
    }

    public void Submit(long version, Guid? contractId, Guid policyVersionId, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.Draft, CreditApplicationStatus.InformationRequested);
        if (Type == CreditApplicationType.Corporate && contractId is null)
            throw new CreditApplicationException("credit.organization_not_eligible", 422);
        OrganizationContractId = contractId;
        RiskPolicyVersionId = policyVersionId;
        RiskAssessmentId = null;
        RecommendedAmountRial = MaximumEligibleAmountRial = null;
        TermsAcceptedAtUtc = SubmittedAtUtc = now;
        AssignedOfficerId = null;
        ReviewedAtUtc = null;
        ReasonCode = CustomerVisibleMessage = InternalNotes = null;
        Record(CreditApplicationStatus.Submitted, "submitted", actor, now);
        Record(CreditApplicationStatus.Assessing, "assessment_started", actor, now);
    }

    public void Assess(Guid assessmentId, long recommendation, long maximum, CreditApplicationStatus outcome, string? reason,
        Guid actor, DateTimeOffset now)
    {
        Expect(Version, CreditApplicationStatus.Assessing);
        if (outcome is not (CreditApplicationStatus.PendingReview or CreditApplicationStatus.InformationRequested or CreditApplicationStatus.Rejected) ||
            recommendation < 0 || recommendation > maximum || recommendation > RequestedAmountRial)
            throw new InvalidOperationException("Invalid credit assessment outcome.");
        RiskAssessmentId = assessmentId;
        RecommendedAmountRial = recommendation;
        MaximumEligibleAmountRial = maximum;
        ReasonCode = reason;
        Record(outcome, "assessed", actor, now);
    }

    public void Assign(long version, Guid officer, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.PendingReview);
        AssignedOfficerId = officer;
        ReviewedAtUtc = now;
        Record(Status, "officer_assigned", actor, now);
    }

    public void RequestInformation(long version, string reason, string? message, string? notes, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.PendingReview);
        if (AssignedOfficerId != actor) throw new CreditApplicationException("credit.application_officer_required", 403);
        Review(CreditApplicationStatus.InformationRequested, "information_requested", reason, message, notes, actor, now);
    }

    public void Reject(long version, string reason, string? message, string? notes, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.PendingReview);
        Review(CreditApplicationStatus.Rejected, "rejected", reason, message, notes, actor, now);
    }

    public void Approve(long version, long amount, long freshMaximum, Guid freshAssessmentId, string? notes, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.PendingReview);
        if (amount <= 0 || amount > RequestedAmountRial || amount > MaximumEligibleAmountRial || amount > freshMaximum || MaximumEligibleAmountRial is null)
            throw new CreditApplicationException("credit.approved_amount_out_of_bounds", 422);
        if (AssignedOfficerId is null) throw new CreditApplicationException("credit.application_assignment_required");
        ApprovedAmountRial = amount;
        ApprovedBy = actor;
        ApprovedAtUtc = now;
        RiskAssessmentId = freshAssessmentId;
        MaximumEligibleAmountRial = Math.Min(MaximumEligibleAmountRial.Value, freshMaximum);
        Review(CreditApplicationStatus.Approved, "approved", null, null, notes, actor, now);
    }

    public void Activate(long version, Guid facilityId, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.Approved);
        if (facilityId == Guid.Empty) throw new InvalidOperationException("Activation did not produce a facility.");
        FacilityId = facilityId;
        Record(CreditApplicationStatus.Activated, "activated", actor, now);
    }

    public void Withdraw(long version, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.Draft, CreditApplicationStatus.PendingReview, CreditApplicationStatus.InformationRequested);
        Record(CreditApplicationStatus.Cancelled, "withdrawn", actor, now);
    }

    public void Expire(long version, Guid actor, DateTimeOffset now)
    {
        Expect(version, CreditApplicationStatus.Draft, CreditApplicationStatus.PendingReview,
            CreditApplicationStatus.InformationRequested, CreditApplicationStatus.Approved);
        Record(CreditApplicationStatus.Expired, "expired", actor, now);
    }

    private void SetTerms(ApplicationSelection selection)
    {
        var (product, version, type, org, membership, program, amount) = selection;
        if (product == Guid.Empty || version == Guid.Empty || amount <= 0 ||
            (type == CreditApplicationType.Individual && (org is not null || membership is not null || program is not null)) ||
            (type == CreditApplicationType.Corporate &&
                (org is null || org == Guid.Empty || membership is null || membership == Guid.Empty || program is null || program == Guid.Empty)))
            throw new CreditApplicationException("credit.application_terms_invalid", 400);
        ProductId = product;
        ProductVersionId = version;
        Type = type;
        ScopeOrganizationId = org ?? Guid.Empty;
        EmployeeMembershipId = membership;
        OrganizationProgramId = program;
        RequestedAmountRial = amount;
    }

    private void Review(CreditApplicationStatus outcome, string action, string? reason, string? message, string? notes,
        Guid actor, DateTimeOffset now)
    {
        ReviewedAtUtc = now;
        ReasonCode = reason;
        InternalNotes = notes;
        CustomerVisibleMessage = message;
        Record(outcome, action, actor, now);
    }

    private void Record(CreditApplicationStatus status, string action, Guid actor, DateTimeOffset now)
    {
        Status = status;
        UpdatedAtUtc = now;
        Version = checked(Version + 1);
        History.Add(new(Id, Version, status, action, actor, now, ReasonCode, CustomerVisibleMessage, InternalNotes,
            AssignedOfficerId, ProductVersionId, RiskPolicyVersionId, RiskAssessmentId, OrganizationContractId,
            RequestedAmountRial, RecommendedAmountRial, MaximumEligibleAmountRial, ApprovedAmountRial, TermsAcceptedAtUtc));
    }
}

internal sealed record ApplicationHistory(Guid ApplicationId, long Version, CreditApplicationStatus Status, string Action,
    Guid ActorId, DateTimeOffset AtUtc, string? ReasonCode, string? CustomerVisibleMessage, string? InternalNotes,
    Guid? AssignedOfficerId, Guid ProductVersionId, Guid? RiskPolicyVersionId, Guid? RiskAssessmentId,
    Guid? OrganizationContractId, long RequestedAmountRial, long? RecommendedAmountRial, long? MaximumEligibleAmountRial,
    long? ApprovedAmountRial, DateTimeOffset? TermsAcceptedAtUtc);
