using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RY.Customers.Contracts;
using RY.Lending.Contracts;
using RY.Lending.Application;

namespace RY.Lending.Presentation;

internal static class LoanEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/admin/loans", (ILoanBook loans, Guid? customerId, Guid? id, int? page, CancellationToken ct) =>
            loans.ListAsync(customerId, id, page ?? 1, ct)).RequireAuthorization("Admin", "lending.read").WithTags("Lending");
        app.MapGet("/api/v1/admin/installments", (IInstallmentRegister register, int? page, string? balance, CancellationToken ct) =>
            register.List(page ?? 1, balance, ct)).RequireAuthorization("Admin", "lending.read").WithTags("Lending");
        app.MapGet("/api/v1/customers/me/loans", async (ILoanBook loans, ICustomerCreditLookup customers, ClaimsPrincipal user,
            Guid? id, int? page, CancellationToken ct) =>
        {
            var profile = await customers.GetForIdentityAsync(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);
            if (profile is null) throw new LendingError("lending.customer_not_found", 404);
            return await loans.ListAsync(profile.CustomerId, id, page ?? 1, ct);
        }).RequireAuthorization("Customer").WithTags("Lending");
        var repayment = app.MapGroup("/api/v1/customers/me/loans/{loanId:guid}/repayments").RequireAuthorization("Customer").WithTags("Lending");
        repayment.MapPost("", async (Guid loanId, RepaymentInput input, IRepayments service, ICustomerCreditLookup customers, HttpContext http, CancellationToken ct) =>
            await service.Start(await Customer(customers, http.User, ct), loanId, input, http.Request.Headers["Idempotency-Key"].ToString(), ct));
        repayment.MapGet("", async (Guid loanId, IRepayments service, ICustomerCreditLookup customers, ClaimsPrincipal actor, CancellationToken ct) =>
            await service.List(await Customer(customers, actor, ct), loanId, ct));
    }

    private static async Task<Guid> Customer(ICustomerCreditLookup customers, ClaimsPrincipal actor, CancellationToken ct) =>
        (await customers.GetForIdentityAsync(Guid.Parse(actor.FindFirstValue(ClaimTypes.NameIdentifier)!), ct))?.CustomerId
            ?? throw new LendingError("lending.customer_not_found", 404);
}
