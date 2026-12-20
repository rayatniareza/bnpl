using System.Text.Json;
using RY.Audit.Contracts;
using RY.Customers.Domain;
using RY.Identity.Contracts;

namespace RY.Customers.Application;

internal sealed record Actor(Guid Id, Guid Correlation, HashSet<string> Permissions)
{
    public bool Sensitive => Permissions.Contains("customers.read_sensitive");
    public bool Documents => Permissions.Contains("customers.documents.read");
    public bool History => Permissions.Contains("customers.kyc.read");
    public bool Notes => Permissions.Contains("customers.kyc.review");
}

internal sealed class Provisioner(ICustomerStore store, TimeProvider clock, Actor actor, IAuditWriter audit) : ICustomerProvisioner
{
    public async Task<Guid> EnsureAsync(Guid identityId, string mobile, CancellationToken ct)
    {
        var existing = await store.LinkAsync(identityId, ct);
        if (existing != null)
        {
            if (existing.Mobile != mobile) throw new InvalidOperationException("Customer projection mismatch");
            return existing.Id;
        }
        var now = clock.GetUtcNow();
        var c = await store.CreateAsync(identityId, mobile, now, ct);
        await store.SaveAsync(new(Guid.NewGuid(), c.Id, identityId, actor.Correlation, "CustomerRegistered",
            null, c.Status.ToString(), null, now), ct);
        await audit.WriteAsync("Customers", "CustomerRegistered", "Customer", c.Id, actorId: identityId);
        return c.Id;
    }
}

internal sealed record Reply(object? Data = null, string? Error = null, string[]? Fields = null)
{
    public static Reply Missing => new(Error: "customer.not_found");
    public static Reply Denied => new(Error: "customer.forbidden");
    public static Reply Conflict => new(Error: "customer.conflict");
    public static Reply Invalid(params string[] fields) => new(Error: "customer.invalid", Fields: fields);
}

internal sealed record Image(byte[] Bytes, string Type);

internal sealed partial class CustomerService(ICustomerStore store, Actor actor, TimeProvider clock,
    IAuditWriter audit, ICustomerAccess access, IDocumentStorage storage)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private Task<Customer?> Self(bool write, CancellationToken ct) => store.FindAsync(new(IdentityId: actor.Id), write, ct);

    private async Task Record(Customer c, string action, CancellationToken ct, string? before = null,
        string? after = null, string? reason = null, string target = "Customer", Guid? id = null)
    {
        await store.SaveAsync(new(Guid.NewGuid(), c.Id, actor.Id, actor.Correlation, action, before,
            after, reason, Now), ct);
        await audit.WriteAsync("Customers", action, target, id ?? c.Id, actorId: actor.Id);
    }

    public async Task<Reply> Me(string view, CancellationToken ct)
    {
        var c = await Self(false, ct);
        if (c == null) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended) return Reply.Denied;
        return view switch
        {
            "/onboarding" => new(Onboarding.For(c)),
            "/kyc" => new(KycView.For(c, c.Current, self: true)),
            "/kyc/history" => new(KycView.HistoryFor(c, self: true)),
            "/documents" => new(DocumentView.Latest(c.Current)),
            _ => new(CustomerView.For(c, self: true))
        };
    }

    public async Task<Reply> Edit(Profile p, bool draft, CancellationToken ct)
    {
        var today = BusinessDate.Today(Now);
        var validation = new ProfileValidator(today).Validate(p);
        if (!validation.IsValid) return Reply.Invalid(validation.Errors.Select(e =>
            JsonNamingPolicy.CamelCase.ConvertName(e.PropertyName)).Distinct().ToArray());
        var c = await Self(true, ct);
        if (c == null) return Reply.Missing;
        if (draft && c.KycStatus != Verification.Draft || p.Version != null &&
            p.Version != (draft ? c.Current?.Version : c.Version)) return Reply.Conflict;
        var person = new PersonalInfo(Profile.Clean(p.FirstName, c.Person.FirstName),
            Profile.Clean(p.LastName, c.Person.LastName), Profile.Clean(p.NationalId, c.Person.NationalId),
            p.Parsed(today) ?? c.Person.BirthDate);
        var before = c.KycStatus;
        if (!c.Edit(person, p.Email == null ? c.Email : string.IsNullOrEmpty(p.Email) ? null : p.Email,
            Profile.Clean(p.PostalCode, c.PostalCode), Profile.Clean(p.Province, c.Province), Profile.Clean(p.City, c.City),
            Profile.Clean(p.Address, c.Address), Now)) return Reply.Conflict;
        await Record(c, "CustomerProfileUpdated", ct, before.ToString(), c.KycStatus.ToString());
        if (before != c.KycStatus) await audit.WriteAsync("Customers", "KycReopened", "KycApplication", c.Current!.Id);
        return draft ? new(KycView.For(c, c.Current, self: true)) : new(CustomerView.For(c, self: true));
    }

    public async Task<Reply> ChangeKyc(bool submit, CancellationToken ct)
    {
        var c = await Self(true, ct);
        if (c == null) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended) return Reply.Denied;
        var before = c.KycStatus;
        if (submit)
        {
            if (c.Current?.Submit(Now) != true) return Reply.Conflict;
            c.Touch(Now);
        }
        else if (!c.Start(Now)) return Reply.Conflict;
        await Record(c, submit ? "KycSubmitted" : "KycDraftCreated", ct, before.ToString(), c.KycStatus.ToString(),
            target: "KycApplication", id: c.Current!.Id);
        return new(KycView.For(c, c.Current, self: true));
    }

    public async Task<Reply> Upload(string type, Stream stream, string mime, string name, CancellationToken ct)
    {
        if (!Enum.GetNames<DocumentType>().Contains(type)) return Reply.Invalid("documentType");
        var c = await Self(true, ct);
        if (c == null) return Reply.Missing;
        if (c.Status == AccountStatus.Suspended) return Reply.Denied;
        if (c.Current is not { Status: Verification.Draft } a) return Reply.Conflict;
        StoredDocument stored;
        try { stored = await storage.StageAsync(stream, mime, name, ct); }
        catch (DocumentValidationException e) { return new(Error: e.Code, Fields: ["file"]); }
        var doc = a.Attach(Enum.Parse<DocumentType>(type), stored.Key, stored.ContentType, stored.SizeBytes,
            stored.Sha256, actor.Id, Now)!;
        c.Touch(Now);
        await Record(c, doc.Version == 1 ? "DocumentUploaded" : "DocumentReplaced", ct, target: "Document", id: doc.Id);
        return new(DocumentView.For(doc));
    }

    public async Task<Reply> Download(Guid id, bool self, CancellationToken ct)
    {
        var c = self ? await Self(false, ct) : await store.FindAsync(new(DocumentId: id), false, ct);
        if (c == null || self && c.Status == AccountStatus.Suspended) return Reply.Missing;
        var doc = c.Applications.Where(a => self || a.SubmittedAt != null)
            .SelectMany(a => self ? a.Documents.AsEnumerable() : a.Latest).SingleOrDefault(d => d.Id == id);
        if (doc == null) return Reply.Missing;
        var bytes = await storage.ReadAsync(doc.StorageKey, ct);
        if (bytes == null) return Reply.Missing;
        await audit.WriteAsync("Customers", "DocumentViewed", "Document", id);
        return new(new Image(bytes, doc.ContentType));
    }
}
