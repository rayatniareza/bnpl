using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Text.Json.Serialization;
using RY.Customers.Application;
using RY.Customers.Domain;
using RY.Identity.Contracts;

namespace RY.Customers.Presentation;

internal static class CustomerEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/v1/customers/me").WithTags("Customers").RequireAuthorization("Customer");
        foreach (var (path, type) in new[] { ("", typeof(CustomerView)), ("/onboarding", typeof(Onboarding)),
                     ("/kyc", typeof(KycView)), ("/kyc/history", typeof(KycView[])), ("/documents", typeof(DocumentView[])) })
            me.MapGet(path, (CustomerService s, CancellationToken ct) => Send(s.Me(path, ct))).Produces(200, type);
        me.MapPut("/profile", (Profile p, CustomerService s, CancellationToken ct) => Send(s.Edit(p, false, ct))).Produces<CustomerView>();
        me.MapPut("/kyc/draft", (Profile p, CustomerService s, CancellationToken ct) => Send(s.Edit(p, true, ct))).Produces<KycView>();
        me.MapPost("/kyc", (CustomerService s, CancellationToken ct) => Send(s.ChangeKyc(false, ct))).Produces<KycView>();
        me.MapPost("/kyc/submit", (CustomerService s, CancellationToken ct) => Send(s.ChangeKyc(true, ct))).Produces<KycView>();
        me.MapGet("/kyc/follow-ups", (CustomerService s, CancellationToken ct) => Send(s.MyFollowUps(ct)))
            .Produces<FollowUpView[]>();
        me.MapPost("/kyc/follow-ups", (FollowUpForm request, CustomerService s, CancellationToken ct) =>
            Send(s.CreateFollowUp(request.ApplicationId, request.Version, ct), StatusCodes.Status201Created))
            .Produces<FollowUpView>(StatusCodes.Status201Created);
        me.MapPost("/documents", Upload).Accepts<UploadForm>("multipart/form-data").Produces<DocumentView>();
        me.MapGet("/documents/{id:guid}", (Guid id, CustomerService s, CancellationToken ct) => Send(s.Download(id, true, ct)))
            .Produces(200, typeof(byte[]), "image/jpeg", "image/png");

        var admin = app.MapGroup("/api/v1/admin").WithTags("Customer management").RequireAuthorization("Admin");
        var customers = admin.MapGroup("/customers").RequireAuthorization("customers.read");
        customers.MapGet("", ([AsParameters] Filters f, CustomerService s, CancellationToken ct) => Send(s.Customers(f, false, ct)))
            .Produces<Page<CustomerView>>();
        customers.MapPost("/search", (Filters f, CustomerService s, CancellationToken ct) => Send(s.Customers(f, true, ct)))
            .Produces<Page<CustomerView>>();
        customers.MapGet("/metrics", (CustomerService s, CancellationToken ct) => Send(s.Summary(ct))).Produces<Metrics>();
        customers.MapGet("/{id:guid}", (Guid id, bool? sensitive, CustomerService s, CancellationToken ct) =>
            Send(s.Details(id, false, sensitive == true, ct))).Produces<CustomerView>();
        customers.MapGet("/{id:guid}/activity", (Guid id, [AsParameters] Filters f, CustomerService s, CancellationToken ct) =>
            Send(s.Activity(id, f, ct))).Produces<Page<ActivityView>>();
        customers.MapGet("/{id:guid}/sessions", (Guid id, CustomerService s, CancellationToken ct) => Send(s.Sessions(id, null, ct)))
            .RequireAuthorization("identity.sessions.read").Produces<SessionView[]>();
        customers.MapPost("/{id:guid}/sessions/revoke", (Guid id, Decision d, CustomerService s, CancellationToken ct) =>
            Send(s.Sessions(id, d, ct))).RequireAuthorization("identity.sessions.revoke").Produces(204);
        foreach (var action in new[] { "suspend", "activate" })
            customers.MapPost("/{id:guid}/" + action, (Guid id, Decision d, CustomerService s, CancellationToken ct) =>
                Send(s.Suspend(id, action == "suspend", d, ct))).RequireAuthorization("customers." + action).Produces<CustomerView>();

        var kyc = admin.MapGroup("/kyc/applications").RequireAuthorization("customers.kyc.read");
        kyc.MapGet("", ([AsParameters] Filters f, CustomerService s, CancellationToken ct) => Send(s.Queue(f, ct))).Produces<Page<KycView>>();
        kyc.MapGet("/{id:guid}", (Guid id, bool? sensitive, CustomerService s, CancellationToken ct) =>
            Send(s.Details(id, true, sensitive == true, ct))).Produces<KycView>();
        kyc.MapGet("/{id:guid}/follow-ups", (Guid id, CustomerService s, CancellationToken ct) =>
            Send(s.ApplicationFollowUps(id, ct))).Produces<FollowUpView[]>();
        kyc.MapPost("/{id:guid}/follow-ups/{trackingReference:guid}/resolve",
                (Guid id, Guid trackingReference, CustomerService s, CancellationToken ct) =>
                    Send(s.ResolveFollowUp(id, trackingReference, ct)))
            .RequireAuthorization("customers.kyc.review").Produces<FollowUpView>();
        foreach (var (path, permission, status) in new[] { ("assign", "review", Verification.UnderReview),
                     ("approve", "approve", Verification.Approved), ("reject", "reject", Verification.Rejected),
                     ("request-changes", "request_changes", Verification.ChangesRequested) })
            kyc.MapPost("/{id:guid}/" + path, (Guid id, Decision? d, CustomerService s, CancellationToken ct) =>
                Send(s.ReviewKyc(id, status, d ?? new(null, null, null), ct)))
                .RequireAuthorization("customers.kyc." + permission).Produces<KycView>();

        var docs = admin.MapGroup("/documents").RequireAuthorization("customers.documents.read");
        docs.MapGet("/{id:guid}", (Guid id, CustomerService s, CancellationToken ct) => Send(s.Download(id, false, ct)))
            .Produces(200, typeof(byte[]), "image/jpeg", "image/png");
        foreach (var (path, status) in new[] { ("approve", Review.Approved), ("reject", Review.Rejected),
                     ("request-replacement", Review.ReplacementRequested) })
            docs.MapPost("/{id:guid}/" + path, (Guid id, Decision? d, CustomerService s, CancellationToken ct) =>
                Send(s.ReviewFile(id, status, d ?? new(null, null, null), ct)))
                .RequireAuthorization("customers.documents.review").Produces<DocumentView>();
    }

    private sealed record UploadForm(string DocumentType, IFormFile File);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record FollowUpForm(Guid ApplicationId,
        [property: JsonNumberHandling(JsonNumberHandling.Strict)] int Version);
    private static async Task<IResult> Upload(HttpRequest req, CustomerService service, CancellationToken ct)
    {
        if (!req.HasFormContentType) return Problem(Reply.Invalid("file"));
        IFormCollection form;
        try { form = await req.ReadFormAsync(ct); }
        catch (InvalidDataException) { return Problem(Reply.Invalid("file")); }
        if (form.Files.Count != 1 || form.Files.GetFile("file") is not { } file) return Problem(Reply.Invalid("file"));
        await using var stream = file.OpenReadStream();
        return await Send(service.Upload(form["documentType"].ToString(), stream, file.ContentType, file.FileName, ct));
    }

    private static async Task<IResult> Send(Task<Reply> task, int statusCode = StatusCodes.Status200OK)
    {
        var reply = await task;
        if (reply.Error != null) return Problem(reply);
        return reply.Data switch
        {
            Image image => Results.File(image.Bytes, image.Type),
            null => Results.NoContent(),
            _ when statusCode == StatusCodes.Status200OK => Results.Ok(reply.Data),
            _ => Results.Json(reply.Data, statusCode: statusCode)
        };
    }

    private static IResult Problem(Reply reply)
    {
        var status = reply.Error switch
        {
            "customer.not_found" => 404, "customer.forbidden" => 403,
            "customer.conflict" or "kyc.identity_conflict" or "kyc.follow_up_open" => 409, _ => 400
        };
        return Results.Problem(statusCode: status, extensions: new Dictionary<string, object?>
        {
            ["code"] = reply.Error, ["errors"] = reply.Fields?.ToDictionary(k => k, _ => new[] { "Invalid value" })
        });
    }
}
