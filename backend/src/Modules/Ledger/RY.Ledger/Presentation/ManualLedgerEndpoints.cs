using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using RY.Ledger.Application;
using RY.Ledger.Contracts;

namespace RY.Ledger.Presentation;

internal static class ManualLedgerEndpoints
{
    internal static void MapManualLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        var finance = app.MapGroup("/api/v1/admin/finance").RequireAuthorization("Admin").WithTags("Finance");
        finance.AddEndpointFilter(async (context, next) =>
        {
            try { return await next(context); }
            catch (LedgerException failure)
            {
                return Results.Problem(statusCode: failure.Status,
                    extensions: new Dictionary<string, object?> { ["code"] = failure.Code });
            }
        });

        var accounts = finance.MapGroup("/accounts").RequireAuthorization("finance.accounts.read");
        accounts.MapGet("", ([AsParameters] LedgerFilter filter, IManualLedger ledger, CancellationToken ct) =>
            ledger.AccountsAsync(filter, ct));
        accounts.MapGet("/{id:guid}", (Guid id, IManualLedger ledger, CancellationToken ct) => ledger.AccountAsync(id, ct));
        accounts.MapGet("/{id:guid}/history", (Guid id, IManualLedger ledger, CancellationToken ct) =>
            ledger.AccountHistoryAsync(id, ct));
        accounts.MapPost("", (AccountInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.CreateAccountAsync(input, Actor(http), ct)).RequireAuthorization("finance.accounts.manage");
        accounts.MapPut("/{id:guid}", (Guid id, AccountEdit input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.EditAccountAsync(id, input, Actor(http), ct)).RequireAuthorization("finance.accounts.manage");

        var parties = finance.MapGroup("/parties").RequireAuthorization("finance.parties.read");
        parties.MapGet("", ([AsParameters] LedgerFilter filter, IManualLedger ledger, CancellationToken ct) =>
            ledger.PartiesAsync(filter, ct));
        parties.MapGet("/{id:guid}", (Guid id, IManualLedger ledger, CancellationToken ct) => ledger.PartyAsync(id, ct));
        parties.MapPost("", (PartyInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.CreatePartyAsync(input, Actor(http), ct)).RequireAuthorization("finance.parties.manage");

        var periods = finance.MapGroup("/periods").RequireAuthorization("finance.periods.read");
        periods.MapGet("", ([AsParameters] LedgerFilter filter, IManualLedger ledger, CancellationToken ct) =>
            ledger.PeriodsAsync(filter, ct));
        periods.MapGet("/{id:guid}", (Guid id, IManualLedger ledger, CancellationToken ct) => ledger.PeriodAsync(id, ct));
        periods.MapPost("", (PeriodInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.CreatePeriodAsync(input, Actor(http), ct)).RequireAuthorization("finance.periods.manage");
        periods.MapPost("/{id:guid}/close", (Guid id, ActionInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.ClosePeriodAsync(id, input, Actor(http), ct)).RequireAuthorization("finance.periods.close");

        finance.MapGet("/cash-holds", async (int? page, IOperatingCashGuard cash, CancellationToken ct) =>
            page is < 1 or > 100_000 ? Results.Problem(statusCode: 400, title: "Invalid page") : Results.Ok(await cash.ActiveHoldsAsync(page ?? 1, ct)))
            .RequireAuthorization("finance.reports.read");

        var journals = finance.MapGroup("/journals").RequireAuthorization("finance.journals.read");
        journals.MapGet("/{id:guid}", (Guid id, IManualLedger ledger, CancellationToken ct) => ledger.JournalAsync(id, ct));
        journals.MapGet("/{id:guid}/history", (Guid id, IManualLedger ledger, CancellationToken ct) => ledger.HistoryAsync(id, ct));
        journals.MapPost("", (JournalInput input, [FromHeader(Name = "Idempotency-Key")] string? key,
            HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.CreateDraftAsync(input, key, Actor(http), ct)).RequireAuthorization("finance.journals.create");
        journals.MapPut("/{id:guid}", (Guid id, JournalInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.EditDraftAsync(id, input, Actor(http), ct)).RequireAuthorization("finance.journals.create");
        journals.MapPost("/{id:guid}/submit", (Guid id, ActionInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.SubmitAsync(id, input, Actor(http), ct)).RequireAuthorization("finance.journals.submit");
        journals.MapPost("/{id:guid}/approve", (Guid id, ActionInput input, [FromHeader(Name = "Idempotency-Key")] string key,
            HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.ApproveAsync(id, input, key, Actor(http), ct)).RequireAuthorization("finance.journals.approve");
        journals.MapPost("/{id:guid}/reject", (Guid id, ActionInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.RejectAsync(id, input, Actor(http), ct)).RequireAuthorization("finance.journals.reject");
        journals.MapPost("/{id:guid}/cancel", (Guid id, ActionInput input, HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.CancelAsync(id, input, Actor(http), ct)).RequireAuthorization("finance.journals.create");
        journals.MapPost("/{id:guid}/request-reversal", (Guid id, ReversalInput input, [FromHeader(Name = "Idempotency-Key")] string key,
            HttpContext http, IManualLedger ledger, CancellationToken ct) =>
            ledger.RequestReversalAsync(id, input, key, Actor(http), ct)).RequireAuthorization("finance.reversals.request");
    }

    private static Operator Actor(HttpContext http)
    {
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id == Guid.Empty)
            throw new UnauthorizedAccessException();
        // Use the host-normalized correlation identifier shared with Audit, never a body field.
        return new(id, http.Response.Headers["X-Correlation-ID"].ToString(),
            http.User.HasClaim("permission", "finance.reversals.approve"));
    }
}
