using System.Data.Common;
using System.Diagnostics;
using System.Transactions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.AspNetCore.WebUtilities;
using RY.SharedKernel;
using RY.Ledger.Contracts;
using RY.Credit.Contracts;

namespace RY.Api;

internal static class ApiErrors
{
    public static int Status(ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => 400,
        ErrorKind.Domain => 422,
        ErrorKind.NotFound => 404,
        ErrorKind.Conflict => 409,
        ErrorKind.Unauthorized => 401,
        ErrorKind.Forbidden => 403,
        ErrorKind.Unavailable => 503,
        _ => 500
    };

    public static IResult Problem(Error error) => Problem(Status(error.Kind), error.Code);

    public static IResult Problem(int status, string? code = null, Dictionary<string, string[]>? errors = null)
    {
        var title = ReasonPhrases.GetReasonPhrase(status);
        var extensions = new Dictionary<string, object?> { ["code"] = code ?? title.ToUpperInvariant().Replace(' ', '_') };
        if (errors != null) extensions.Add("errors", errors);
        return Results.Problem(statusCode: status, title: title, type: "about:blank", extensions: extensions);
    }

    public static async Task Handle(HttpContext context, RequestDelegate next)
    {
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted) context.Response.StatusCode = 499;
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var problem = ex switch
            {
                ValidationException invalid => Problem(400, "VALIDATION_FAILED", invalid.Errors
                    .GroupBy(e => e.PropertyName).ToDictionary(g => g.Key, _ => new[] { "Invalid value." })),
                BadHttpRequestException bad => Problem(bad.StatusCode),
                UnauthorizedAccessException => Problem(403),
                LedgerException ledger => Problem(ledger.Status, ledger.Code),
                CreditOperationException credit => Problem(credit.Status, credit.Code),
                RY.Orders.Contracts.OrderError order => Problem(order.Status, order.Message),
                RY.Lending.Contracts.LendingError lending => Problem(lending.Status, lending.Message),
                RY.Settlement.Contracts.SettlementError settlement => Problem(settlement.Status, settlement.Message),
                RY.Treasury.Contracts.TreasuryError treasury => Problem(treasury.Status, treasury.Message),
                RY.Payments.Contracts.PaymentException payment => Problem(payment.Message switch
                {
                    "payment.not_found" => 404,
                    "payment.invalid_page" or "payment.invalid" => 400,
                    "payment.simulation_forbidden" => 403,
                    _ => 409
                }, payment.Message),
                CreditApplicationException application => Problem(application.Status, application.Code),
                TransactionInDoubtException => Problem(503, "COMMIT_OUTCOME_UNKNOWN"),
                TransactionAbortedException => Problem(409, "TRANSACTION_ABORTED"),
                DbUpdateConcurrencyException => Problem(409, "CONCURRENCY_CONFLICT"),
                DbUpdateException { InnerException: PostgresException { SqlState: "23505" } } => Problem(409, "DUPLICATE_RECORD"),
                PostgresException { SqlState: "40001" or "40P01" } => Problem(409, "CONCURRENCY_CONFLICT"),
                DbUpdateException { InnerException: DbException { IsTransient: true } }
                    when context.Request.Path.StartsWithSegments("/api/v1/admin/crm") => Problem(503, "DEPENDENCY_UNAVAILABLE"),
                DbException or TimeoutException => Problem(503, "DEPENDENCY_UNAVAILABLE"),
                _ => Problem(500, "INTERNAL_ERROR")
            };
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RY.Api")
                .LogError("Request failed ({FailureKind})", ex.GetType().Name);
            await problem.ExecuteAsync(context);
        }
    }
}
