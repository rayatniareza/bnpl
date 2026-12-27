using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.DocumentImages;
using RY.Identity.Contracts;
using RY.Merchants.Application;
using RY.Merchants.Domain;

namespace RY.Merchants.Presentation;

internal static class MerchantEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/customers/me/merchant-directory", (int? page, MerchantService service, CancellationToken ct) =>
            Send(() => service.Directory(page, ct))).RequireAuthorization("Customer").WithTags("Merchant directory")
            .Produces<MerchantDirectoryPage>();
        var admin = app.MapGroup("/api/v1/admin").WithTags("Merchant management").RequireAuthorization("Admin", "merchants.read");
        var root = admin.MapGroup("/merchants");
        root.MapGet("", (int? page, int? pageSize, string? search, string? status, string? sort, string? direction, MerchantService s, CancellationToken ct) =>
            Send(() => s.Search(page, pageSize, search, status, sort, direction, ct))).Produces<MerchantPage<MerchantView>>();
        root.MapGet("/metrics", (MerchantService s, CancellationToken ct) => Send(() => s.Metrics(ct))).Produces<MerchantMetrics>();
        root.MapPost("", (ProfileInput p, MerchantService s, CancellationToken ct) => Send(() => s.Create(p, ct)))
            .RequireAuthorization("merchants.create").Produces<MerchantView>();
        root.MapPost("/commission-preview", (PreviewInput p, MerchantService s) => Send(() => Task.FromResult(s.Preview(p))))
            .RequireAuthorization("merchants.contracts.manage").Produces<PreviewView>();

        var merchant = root.MapGroup("/{merchantId:guid}");
        merchant.MapGet("", (Guid merchantId, bool? sensitive, MerchantService s, CancellationToken ct) => Send(() => s.Profile(merchantId, sensitive == true, ct))).Produces<MerchantView>();
        merchant.MapPut("", (Guid merchantId, ProfileInput p, MerchantService s, CancellationToken ct) => Send(() => s.EditProfile(merchantId, p, ct)))
            .RequireAuthorization("merchants.update").Produces<MerchantView>();
        foreach (var (action, permission) in new[] { ("submit", "update"), ("verify", "approve"), ("activate", "approve"), ("reject", "approve"), ("suspend", "suspend"), ("reactivate", "approve") })
            merchant.MapPost("/" + action, (Guid merchantId, Decision? d, MerchantService s, CancellationToken ct) =>
                Send(() => s.Lifecycle(merchantId, action, d ?? new(), ct))).RequireAuthorization("merchants." + permission).Produces<MerchantView>();

        var categories = admin.MapGroup("/merchant-categories");
        categories.MapGet("", (MerchantService s, CancellationToken ct) => Send(() => s.Categories(ct))).Produces<CategoryView[]>();
        categories.MapPost("", (CategoryInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveCategory(null, p, ct)))
            .RequireAuthorization("merchants.categories.manage").Produces<CategoryView>();
        categories.MapPut("/{id:guid}", (Guid id, CategoryInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveCategory(id, p, ct)))
            .RequireAuthorization("merchants.categories.manage").Produces<CategoryView>();

        var portal = app.MapGroup("/api/v1/merchant").WithTags("Merchant portal").RequireAuthorization("Merchant");
        portal.MapGet("/memberships", (MerchantService s, CancellationToken ct) => Send(() => s.Memberships(ct))).Produces<MembershipView[]>();
        portal.MapGet("/me", (Guid? merchantId, MerchantService s, CancellationToken ct) => Send(() => s.Profile(merchantId, false, ct))).Produces<MerchantView>();
        portal.MapPut("/me", (Guid? merchantId, ProfileInput p, MerchantService s, CancellationToken ct) => Send(() => s.EditProfile(merchantId, p, ct))).Produces<MerchantView>();

        MapScoped(merchant, true);
        MapScoped(portal, false);
        MapReviews(merchant);
    }

    private static void MapScoped(RouteGroupBuilder group, bool admin)
    {
        const string item = "/{id:guid}";
        var branches = group.MapGroup("/branches");
        branches.MapGet("", (Guid? merchantId, MerchantService s, CancellationToken ct) => Send(() => s.Branches(merchantId, ct))).Produces<BranchView[]>();
        branches.MapGet(item, (Guid? merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.BranchDetails(merchantId, id, ct))).Produces<BranchView>();
        Policy(branches.MapPost("", (Guid? merchantId, BranchInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveBranch(merchantId, null, p, ct))), admin, "branches.manage").Produces<BranchView>();
        Policy(branches.MapPut(item, (Guid? merchantId, Guid id, BranchInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveBranch(merchantId, id, p, ct))), admin, "branches.manage").Produces<BranchView>();
        foreach (var action in new[] { "activate", "suspend" })
            Policy(branches.MapPost(item + "/" + action, (Guid? merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) =>
                Send(() => s.ChangeBranch(merchantId, id, action == "activate", d ?? new(), ct))), admin, "branches.manage").Produces<BranchView>();

        var terminals = group.MapGroup("/terminals");
        terminals.MapGet("", (Guid? merchantId, Guid? branchId, MerchantService s, CancellationToken ct) => Send(() => s.Terminals(merchantId, branchId, ct))).Produces<TerminalView[]>();
        terminals.MapGet(item, (Guid? merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.TerminalDetails(merchantId, id, ct))).Produces<TerminalView>();
        Policy(terminals.MapPost("", (Guid? merchantId, TerminalInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveTerminal(merchantId, null, p, ct))), admin, "terminals.manage").Produces<TerminalView>();
        Policy(terminals.MapPut(item, (Guid? merchantId, Guid id, TerminalInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveTerminal(merchantId, id, p, ct))), admin, "terminals.manage").Produces<TerminalView>();
        foreach (var action in new[] { "activate", "suspend" })
            Policy(terminals.MapPost(item + "/" + action, (Guid? merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) =>
                Send(() => s.ChangeTerminal(merchantId, id, action == "activate", d ?? new(), ct))), admin, "terminals.manage").Produces<TerminalView>();

        var contracts = group.MapGroup("/contracts");
        contracts.MapGet("", (Guid? merchantId, MerchantService s, CancellationToken ct) => Send(() => s.Agreements(merchantId, ct))).Produces<AgreementView[]>();
        contracts.MapGet(item, (Guid? merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.AgreementDetails(merchantId, id, ct))).Produces<AgreementView>();

        var accounts = group.MapGroup("/bank-accounts");
        accounts.MapGet("", (Guid? merchantId, MerchantService s, CancellationToken ct) => Send(() => s.Accounts(merchantId, ct))).Produces<BankView[]>();
        accounts.MapGet(item, (Guid? merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.AccountDetails(merchantId, id, ct))).Produces<BankView>();
        Policy(accounts.MapPost("", (Guid? merchantId, BankInput p, MerchantService s, CancellationToken ct) => Send(() => s.RequestAccount(merchantId, p, ct))), admin, "accounts.manage").Produces<BankView>();

        var docs = group.MapGroup("/documents");
        Policy(docs.MapGet("", (Guid? merchantId, MerchantService s, CancellationToken ct) => Send(() => s.Documents(merchantId, ct))), admin, "documents.read").Produces<DocumentView[]>();
        Policy(docs.MapGet(item, (Guid? merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.Download(merchantId, id, ct))), admin, "documents.read")
            .Produces(200, typeof(byte[]), "image/jpeg", "image/png");
        Policy(docs.MapPost("", (Guid? merchantId, HttpRequest req, MerchantService s, CancellationToken ct) => Send(() => Upload(merchantId, req, s, ct))), admin, "documents.manage")
            .Accepts<MerchantUploadForm>("multipart/form-data").Produces<DocumentView>();

        var users = group.MapGroup("/users");
        Policy(users.MapGet("", (Guid? merchantId, MerchantService s, CancellationToken ct) => Send(() => s.Users(merchantId, ct))), admin, "users.manage").Produces<UserView[]>();
        Policy(users.MapGet(item, (Guid? merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.UserDetails(merchantId, id, ct))), admin, "users.manage").Produces<UserView>();
        Policy(users.MapPost("", (Guid? merchantId, MembershipInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveUser(merchantId, null, p, ct))), admin, "users.manage").Produces<UserView>();
        Policy(users.MapPut(item, (Guid? merchantId, Guid id, MembershipInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveUser(merchantId, id, p, ct))), admin, "users.manage").Produces<UserView>();
        foreach (var action in new[] { "activate", "suspend" })
            Policy(users.MapPost(item + "/" + action, (Guid? merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) =>
                Send(() => s.ChangeUser(merchantId, id, action, d ?? new(), ct))), admin, "users.manage").Produces<UserView>();
    }

    private static void MapReviews(RouteGroupBuilder merchant)
    {
        const string item = "/{id:guid}";
        var contracts = merchant.MapGroup("/contracts").RequireAuthorization("merchants.contracts.manage");
        contracts.MapPost("", (Guid merchantId, ContractInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveAgreement(merchantId, null, p, false, ct))).Produces<AgreementView>();
        contracts.MapPut(item, (Guid merchantId, Guid id, ContractInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveAgreement(merchantId, id, p, false, ct))).Produces<AgreementView>();
        contracts.MapPost(item + "/replace", (Guid merchantId, Guid id, ContractInput p, MerchantService s, CancellationToken ct) => Send(() => s.SaveAgreement(merchantId, id, p, true, ct))).Produces<AgreementView>();
        foreach (var action in new[] { "submit", "approve", "activate", "suspend", "expire", "terminate", "return-to-draft" })
            contracts.MapPost(item + "/" + action, (Guid merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) => Send(() => s.ChangeAgreement(merchantId, id, action, d ?? new(), ct))).Produces<AgreementView>();

        var accounts = merchant.MapGroup("/bank-accounts").RequireAuthorization("merchants.accounts.approve");
        foreach (var action in new[] { "approve", "reject", "make-primary" })
            accounts.MapPost(item + "/" + action, (Guid merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) => Send(() => s.ReviewAccount(merchantId, id, action, d ?? new(), ct))).Produces<BankView>();

        var docs = merchant.MapGroup("/documents").RequireAuthorization("merchants.documents.review");
        foreach (var action in new[] { "approve", "reject" })
            docs.MapPost(item + "/" + action, (Guid merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) => Send(() => s.ReviewDocument(merchantId, id, action == "approve", d ?? new(), ct))).Produces<DocumentView>();

        var users = merchant.MapGroup("/users").RequireAuthorization("merchants.users.manage");
        users.MapGet(item + "/sessions", (Guid merchantId, Guid id, MerchantService s, CancellationToken ct) => Send(() => s.UserSessions(merchantId, id, ct))).Produces<SessionView[]>();
        users.MapPost(item + "/revoke-sessions", (Guid merchantId, Guid id, Decision? d, MerchantService s, CancellationToken ct) => Send(() => s.ChangeUser(merchantId, id, "revoke-sessions", d ?? new(), ct))).Produces<UserView>();
        users.MapPost(item + "/reset-password", (Guid merchantId, Guid id, MembershipInput p, MerchantService s, CancellationToken ct) => Send(() => s.ResetUserPassword(merchantId, id, p, ct))).Produces<UserView>();
    }

    private static RouteHandlerBuilder Policy(RouteHandlerBuilder route, bool admin, string permission) =>
        admin ? route.RequireAuthorization("merchants." + permission) : route;

    private sealed record MerchantUploadForm(string DocumentType, IFormFile File);
    private static async Task<DocumentView> Upload(Guid? merchantId, HttpRequest request, MerchantService service, CancellationToken ct)
    {
        if (!request.HasFormContentType) throw new MerchantRule("document.invalid_form");
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { throw new MerchantRule("document.invalid_form"); }
        if (form.Files.Count != 1 || form.Files.GetFile("file") is not { } file) throw new MerchantRule("document.invalid_form");
        await using var stream = file.OpenReadStream();
        return await service.Upload(merchantId, form["documentType"].ToString(), stream, file.ContentType, file.FileName, ct);
    }

    private static async Task<IResult> Send<T>(Func<Task<T>> work)
    {
        try
        {
            var value = await work();
            return value is PrivateImage img ? Results.File(img.Content, img.ContentType) : Results.Ok(value);
        }
        catch (MerchantRule e) { return Problem(e.Code, e.Status); }
        catch (MerchantAccessException e) { return Problem(e.Code, e.Status); }
        catch (ImageValidationException e) { return Problem(e.Code, 400); }
    }

    private static IResult Problem(string code, int status) => Results.Problem(statusCode: status,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
