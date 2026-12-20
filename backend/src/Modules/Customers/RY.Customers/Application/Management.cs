using RY.Customers.Domain;

namespace RY.Customers.Application;

internal sealed partial class CustomerService
{
    public async Task<Reply> Customers(Filters f, bool body, CancellationToken ct)
    {
        if (!f.Valid() || !body && f.Term.Length > 0 && !f.Term.StartsWith("RY-C-", StringComparison.OrdinalIgnoreCase))
            return Reply.Invalid("filters");
        if (f.Numeric)
        {
            if (!actor.Sensitive) return Reply.Denied;
            await audit.WriteAsync("Customers", "MobileSearch", "Administrator", actor.Id);
        }
        return new(await store.CustomersAsync(f, ct));
    }

    public async Task<Reply> Queue(Filters f, CancellationToken ct) => !f.Valid(queue: true) || f.Numeric
        ? Reply.Invalid("filters") : new(await store.QueueAsync(f, ct));

    public async Task<Reply> Summary(CancellationToken ct) =>
        new(await store.MetricsAsync(BusinessDate.Midnight(BusinessDate.Today(Now)), ct));

    public async Task<Reply> Details(Guid id, bool application, bool sensitive, CancellationToken ct)
    {
        if (sensitive && !actor.Sensitive) return Reply.Denied;
        var c = await store.FindAsync(application ? new(ApplicationId: id) : new(CustomerId: id), false, ct);
        if (c == null) return Reply.Missing;
        var a = c.Applications.SingleOrDefault(x => x.Id == id && x.SubmittedAt != null);
        if (application && a == null) return Reply.Missing;
        await audit.WriteAsync("Customers", sensitive ? "SensitiveDetailsViewed" : "DetailsViewed",
            application ? "KycApplication" : "Customer", id);
        return application
            ? new(KycView.For(c, a, documents: actor.Documents, sensitive: sensitive, notes: actor.Notes, history: true))
            : new(CustomerView.For(c, sensitive: sensitive, documents: actor.Documents && c.Current?.SubmittedAt != null,
                history: actor.History));
    }

    public async Task<Reply> Activity(Guid id, Filters f, CancellationToken ct)
    {
        if (!f.Valid(activity: true)) return Reply.Invalid("filters");
        if (actor.Sensitive) await audit.WriteAsync("Customers", "CustomerActivityViewed", "Customer", id);
        return new(await store.ActivityAsync(id, f, actor.Sensitive, ct));
    }

    public async Task<Reply> Sessions(Guid id, Decision? revoke, CancellationToken ct)
    {
        if (revoke != null && !revoke.Valid(true)) return Reply.Invalid("reason");
        var c = await store.FindAsync(new(CustomerId: id), revoke != null, ct);
        if (c == null) return Reply.Missing;
        if (revoke == null)
        {
            await audit.WriteAsync("Customers", "CustomerSessionsViewed", "Customer", id);
            return new(await access.SessionsAsync(c.IdentityId, ct));
        }
        await access.RevokeAsync(c.IdentityId, ct);
        await Record(c, "CustomerSessionsRevoked", ct, reason: revoke.Reason);
        return new();
    }

    public async Task<Reply> Suspend(Guid id, bool suspend, Decision request, CancellationToken ct)
    {
        if (!request.Valid(true)) return Reply.Invalid("reason");
        var c = await store.FindAsync(new(CustomerId: id), true, ct);
        if (c == null) return Reply.Missing;
        var before = c.Status;
        if (request.Version != null && request.Version != c.Version || !c.SetSuspended(suspend, request.Reason, Now))
            return Reply.Conflict;
        await access.SetSuspendedAsync(c.IdentityId, suspend, ct);
        await Record(c, suspend ? "CustomerSuspended" : "CustomerActivated", ct, before.ToString(),
            c.Status.ToString(), request.Reason);
        return new(CustomerView.For(c));
    }

    public async Task<Reply> ReviewKyc(Guid id, Verification decision, Decision request, CancellationToken ct)
    {
        if (!request.Valid(decision is Verification.Rejected or Verification.ChangesRequested)) return Reply.Invalid("reason");
        var c = await store.FindAsync(new(ApplicationId: id), true, ct);
        if (c == null) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended || c.Current is not { } a || a.Id != id ||
            request.Version != null && request.Version != a.Version) return Reply.Conflict;
        var before = a.Status;
        if (decision == Verification.UnderReview)
        {
            if (!a.Assign(actor.Id, Now)) return Reply.Conflict;
        }
        else
        {
            if (a.AssignedReviewerId != null && a.AssignedReviewerId != actor.Id) return Reply.Denied;
            if (!a.Decide(actor.Id, decision, request.Reason, request.InternalReviewNotes, Now)) return Reply.Conflict;
            if (decision == Verification.Approved && await store.TakenAsync(c.Id, a.Snapshot.NationalId!, ct))
                return new(Error: "kyc.identity_conflict");
        }
        c.Touch(Now);
        await Record(c, decision == Verification.UnderReview ? "KycAssigned" : "Kyc" + decision, ct,
            before.ToString(), a.Status.ToString(), request.Reason, "KycApplication", id);
        return new(KycView.For(c, a, documents: actor.Documents, notes: actor.Notes));
    }

    public async Task<Reply> ReviewFile(Guid id, Review decision, Decision request, CancellationToken ct)
    {
        if (!request.Valid(decision != Review.Approved)) return Reply.Invalid("reason");
        var c = await store.FindAsync(new(DocumentId: id), true, ct);
        if (c == null) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended || c.Current is not { } a ||
            a.Latest.SingleOrDefault(d => d.Id == id) is not { } doc ||
            request.Version != null && request.Version != doc.Version) return Reply.Conflict;
        if (a.AssignedReviewerId != null && a.AssignedReviewerId != actor.Id) return Reply.Denied;
        if (!a.ReviewDocument(actor.Id, id, decision, request.Reason, Now)) return Reply.Conflict;
        c.Touch(Now);
        await Record(c, "Document" + decision, ct, "Pending", decision.ToString(), request.Reason, "Document", id);
        return new(DocumentView.For(doc));
    }
}
