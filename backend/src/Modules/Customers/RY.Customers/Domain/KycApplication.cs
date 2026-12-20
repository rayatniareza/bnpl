namespace RY.Customers.Domain;

internal sealed class KycApplication
{
    private KycApplication() { }
    public KycApplication(Customer owner, PersonalInfo snapshot, DateTimeOffset now, bool reopen = false)
    {
        CustomerId = owner.Id;
        Snapshot = snapshot;
        ApplicationVersion = (owner.Current?.ApplicationVersion ?? 0) + 1;
        CreatedAt = now;
        if (owner.Current is { } prior)
            foreach (var doc in prior.Latest)
                Documents.Add(doc.CarryForward(Id));
        if (reopen)
        {
            Status = Verification.UnderReview;
            SubmittedAt = now;
        }
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CustomerId { get; private set; }
    public int ApplicationVersion { get; private set; }
    public int Version { get; private set; } = 1;
    public string VerificationMode { get; private set; } = "DevelopmentManualReview";
    public Verification Status { get; private set; } = Verification.Draft;
    public PersonalInfo Snapshot { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public Guid? AssignedReviewerId { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public string? DecisionReasonCode { get; private set; }
    public string? CustomerVisibleMessage { get; private set; }
    public string? InternalReviewNotes { get; private set; }
    public List<CustomerDocument> Documents { get; } = [];
    public CustomerDocument[] Latest => Documents.GroupBy(x => x.DocumentType)
        .Select(g => g.MaxBy(x => x.Version)!).OrderBy(x => x.DocumentType).ToArray();
    public bool Ready => Latest.Length == 2 && Latest.All(d => d.ReviewStatus is Review.Pending or Review.Approved);

    public void UpdateDraft(PersonalInfo person)
    {
        if (Status != Verification.Draft) throw new InvalidOperationException();
        Snapshot = person;
        Version++;
    }

    public CustomerDocument? Attach(DocumentType type, Guid storageKey, string contentType, int sizeBytes,
        string sha256, Guid uploader, DateTimeOffset now)
    {
        if (Status != Verification.Draft || !Enum.IsDefined(type)) return null;
        var version = (Latest.SingleOrDefault(x => x.DocumentType == type)?.Version ?? 0) + 1;
        var doc = new CustomerDocument(Guid.NewGuid(), Id, CustomerId, type, storageKey, contentType,
            sizeBytes, sha256, uploader, now, version);
        Documents.Add(doc);
        Version++;
        return doc;
    }

    public bool Submit(DateTimeOffset now)
    {
        if (Status != Verification.Draft || !Snapshot.Complete || !Ready) return false;
        Status = Verification.Submitted;
        SubmittedAt = now;
        Version++;
        return true;
    }

    public bool Assign(Guid reviewer, DateTimeOffset now)
    {
        if (AssignedReviewerId != null || Status is not (Verification.Submitted or Verification.UnderReview)) return false;
        AssignedReviewerId = reviewer;
        Status = Verification.UnderReview;
        ReviewedAt = now;
        Version++;
        return true;
    }

    public bool ReviewDocument(Guid reviewer, Guid id, Review decision, string? reason, DateTimeOffset now)
    {
        if (Status != Verification.UnderReview || reviewer != AssignedReviewerId ||
            Latest.SingleOrDefault(x => x.Id == id) is not { ReviewStatus: Review.Pending } doc ||
            decision is not (Review.Approved or Review.Rejected or Review.ReplacementRequested) ||
            decision != Review.Approved && string.IsNullOrWhiteSpace(reason)) return false;
        doc.Decide(reviewer, decision, reason, now);
        Version++;
        return true;
    }

    public bool Decide(Guid reviewer, Verification decision, string? message, string? notes, DateTimeOffset now)
    {
        if (Status != Verification.UnderReview || reviewer != AssignedReviewerId ||
            decision is not (Verification.Approved or Verification.Rejected or Verification.ChangesRequested)) return false;
        if (decision == Verification.Approved ? !Ready || Latest.Any(x => x.ReviewStatus != Review.Approved)
            : string.IsNullOrWhiteSpace(message)) return false;
        Status = decision;
        DecidedAt = now;
        ReviewedBy = reviewer;
        DecisionReasonCode = decision.ToString();
        CustomerVisibleMessage = message;
        InternalReviewNotes = notes;
        Version++;
        return true;
    }
}

internal sealed class CustomerDocument(Guid id, Guid applicationId, Guid customerId, DocumentType documentType,
    Guid storageKey, string contentType, int sizeBytes, string sha256, Guid uploadedBy, DateTimeOffset uploadedAt, int version)
{
    public Guid Id { get; private set; } = id;
    public Guid ApplicationId { get; private set; } = applicationId;
    public Guid CustomerId { get; private set; } = customerId;
    public DocumentType DocumentType { get; private set; } = documentType;
    public Guid StorageKey { get; private set; } = storageKey;
    public string ContentType { get; private set; } = contentType;
    public int SizeBytes { get; private set; } = sizeBytes;
    public string Sha256 { get; private set; } = sha256;
    public Guid UploadedBy { get; private set; } = uploadedBy;
    public DateTimeOffset UploadedAt { get; private set; } = uploadedAt;
    public int Version { get; private set; } = version;
    public Review ReviewStatus { get; private set; }
    public string? ReviewReason { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    public CustomerDocument CarryForward(Guid next) => new(Guid.NewGuid(), next, CustomerId, DocumentType,
        StorageKey, ContentType, SizeBytes, Sha256, UploadedBy, UploadedAt, Version)
    {
        ReviewStatus = ReviewStatus == Review.Approved ? Review.Pending : ReviewStatus,
        ReviewReason = ReviewStatus == Review.Approved ? null : ReviewReason
    };

    public void Decide(Guid reviewer, Review decision, string? reason, DateTimeOffset now)
    {
        ReviewStatus = decision;
        ReviewReason = reason;
        ReviewedBy = reviewer;
        ReviewedAt = now;
    }
}
