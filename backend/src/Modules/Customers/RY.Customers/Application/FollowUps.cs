using RY.Customers.Domain;

namespace RY.Customers.Application;

internal sealed record FollowUpView(Guid TrackingReference, Guid ApplicationId, int Version, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt)
{
    public static FollowUpView For(KycFollowUp request) => new(request.TrackingReference, request.ApplicationId,
        request.Version, request.ResolvedAt == null ? "Open" : "Resolved", request.CreatedAt, request.ResolvedAt);
}

internal sealed partial class CustomerService
{
    public async Task<Reply> MyFollowUps(CancellationToken ct)
    {
        var c = await Self(false, ct);
        if (c == null) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended) return Reply.Denied;
        return new(await store.CustomerFollowUpsAsync(c.Id, c.Current?.Id, ct));
    }

    public async Task<Reply> CreateFollowUp(Guid applicationId, int version, CancellationToken ct)
    {
        if (applicationId == Guid.Empty || version <= 0) return Reply.Invalid("applicationId", "version");
        var c = await Self(true, ct);
        if (c == null || !c.Applications.Any(a => a.Id == applicationId)) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended) return Reply.Denied;
        if (c.Current is not { Status: Verification.Submitted or Verification.UnderReview } a ||
            a.Id != applicationId || a.Version != version) return Reply.Conflict;

        var request = new KycFollowUp(a, Now);
        if (!await store.TryCreateFollowUpAsync(request, ct)) return new(Error: "kyc.follow_up_open");
        await Record(c, "KycFollowUpCreated", ct, after: "Open", target: "KycFollowUp", id: request.TrackingReference);
        return new(FollowUpView.For(request));
    }

    public async Task<Reply> ApplicationFollowUps(Guid applicationId, CancellationToken ct)
    {
        var c = await store.FindAsync(new(ApplicationId: applicationId), false, ct);
        if (c == null || !c.Applications.Any(a => a.Id == applicationId && a.SubmittedAt != null)) return Reply.Missing;
        var requests = await store.FollowUpsAsync(c.Id, applicationId, ct);
        await audit.WriteAsync("Customers", "KycFollowUpsViewed", "KycApplication", applicationId);
        return new(requests);
    }

    public async Task<Reply> ResolveFollowUp(Guid applicationId, Guid trackingReference, CancellationToken ct)
    {
        var c = await store.FindAsync(new(ApplicationId: applicationId), true, ct);
        var a = c?.Applications.SingleOrDefault(a => a.Id == applicationId && a.SubmittedAt != null);
        if (c == null || a == null) return Reply.Missing;
        var request = await store.FollowUpForUpdateAsync(c.Id, a.Id, trackingReference, ct);
        if (request == null) return Reply.Missing;
        if (a.AssignedReviewerId != null && a.AssignedReviewerId != actor.Id) return Reply.Denied;
        if (!request.Resolve(Now)) return Reply.Conflict;
        await Record(c, "KycFollowUpResolved", ct, "Open", "Resolved", target: "KycFollowUp", id: trackingReference);
        return new(FollowUpView.For(request));
    }
}
