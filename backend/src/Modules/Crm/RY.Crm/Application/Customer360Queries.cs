using System.Globalization;
using FluentValidation;
using RY.Audit.Contracts;
using RY.Crm.Domain;
using RY.Customers.Contracts;
using RY.Lending.Contracts;

namespace RY.Crm.Application;

internal interface ICustomerAccessScope
{
    Guid[] ForOperator(Guid actorId);
    Guid[] OperatorsForCustomer(Guid customerId, int limit);
}

internal sealed record CustomerLookupRequest(string? Kind, string? Term, string? Purpose, int? Page, int? PageSize);
internal sealed class CustomerLookupValidator : AbstractValidator<CustomerLookupRequest>
{
    public CustomerLookupValidator()
    {
        RuleFor(x => x.Kind).Must(kind => kind is "customerId" or "mobile");
        RuleFor(x => x.Purpose).Equal("customer_support");
        RuleFor(x => x.Page).Must(page => (page ?? 1) is >= 1 and <= 1000);
        RuleFor(x => x.PageSize).Must(size => (size ?? 20) is >= 1 and <= 50);
        RuleFor(x => x.Term).Must((request, term) => term is { Length: > 0 and <= 64 } && (request.Kind switch
        {
            "customerId" => LookupIdentifier.CustomerId(term) is not null,
            "mobile" => LookupIdentifier.Mobile(term) is not null,
            _ => false
        }));
    }
}

internal sealed record CustomerCandidate(Guid Id, string CustomerNumber, string? FirstName, string? LastName, string MaskedMobile, string Status);
internal sealed record CustomerLookupPage(CustomerCandidate[] Items, int Total, int Page, int PageSize);
internal sealed record CustomerHeader(Guid Id, string CustomerNumber, string? FirstName, string? LastName, string MaskedMobile, string Status, DateTimeOffset CreatedAt);
internal sealed record CustomerKyc(string Status, DateTimeOffset AsOfUtc);
internal sealed record RialAmount(string AmountRial, string Currency = "IRR");
internal sealed record InstallmentItem(int Number, string Status, DateOnly DueDate, RialAmount RemainingPrincipal);
internal sealed record ContractItem(string Number, string Status, DateOnly Maturity, RialAmount OutstandingPrincipal, InstallmentItem[] Installments);
internal sealed record CustomerLendingPage(ContractItem[] Items, int Page, bool HasMore, DateTimeOffset AsOfUtc);

internal sealed class Customer360Queries(ICustomerAccessScope scope, ICustomerSupportLookup customers, ILoanBook lending,
    IAuditWriter audit, TimeProvider clock)
{
    private const int LoanPageSize = 50; // ILoanBook's current fixed owner page size.
    internal const int MaximumLoanPage = 1000;

    internal async Task<CustomerLookupPage> LookupAsync(Guid actor, CustomerLookupRequest input, CancellationToken ct)
    {
        var allowed = scope.ForOperator(actor);
        CustomerSupportProfile? profile = null;
        var denied = allowed.Length == 0;
        if (input.Kind == "customerId" && LookupIdentifier.CustomerId(input.Term!) is { } id)
        {
            denied = !allowed.Contains(id);
            if (!denied)
            {
                profile = await Bounded(token => customers.FindAsync(id, token), ct);
                if (profile?.Id != id) profile = null;
            }
        }
        else if (input.Kind == "mobile" && allowed.Length > 0 && LookupIdentifier.Mobile(input.Term!) is { } mobile)
        {
            profile = await Bounded(token => customers.FindByMobileAsync(mobile, allowed, token), ct);
            if (profile is not null && !allowed.Contains(profile.Id)) profile = null;
        }

        await AuditAsync(actor, "CustomerLookup", profile?.Id, denied ? "Denied" : profile is null ? "NotFound" : "Succeeded", ct,
            denied ? "outside_scope" : "customer_support");
        var page = input.Page ?? 1;
        return new(page == 1 && profile is not null ? [new(profile.Id, profile.CustomerNumber, profile.FirstName,
            profile.LastName, profile.MaskedMobile, profile.Status)] : [], profile is null ? 0 : 1, page, input.PageSize ?? 20);
    }

    internal async Task<CustomerHeader?> ProfileAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var profile = await ResolveAsync(actor, id, "CustomerProfile", ct);
        if (profile is null) return null;
        await AuditAsync(actor, "CustomerProfile", id, "Succeeded", ct);
        return new(profile.Id, profile.CustomerNumber, profile.FirstName, profile.LastName, profile.MaskedMobile, profile.Status, profile.CreatedAt);
    }

    internal async Task<CustomerKyc?> KycAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var profile = await ResolveAsync(actor, id, "CustomerKyc", ct);
        if (profile is null) return null;
        await AuditAsync(actor, "CustomerKyc", id, "Succeeded", ct);
        return new(profile.KycStatus, clock.GetUtcNow());
    }

    internal async Task<CustomerLendingPage?> LendingAsync(Guid actor, Guid id, int page, CancellationToken ct)
    {
        if (await ResolveAsync(actor, id, "CustomerLending", ct) is null) return null;
        var rows = await Bounded(token => lending.ListAsync(id, null, page, token), ct);
        if (rows.Length > LoanPageSize || rows.Any(row => row.CustomerId != id || row.Currency != "IRR" || row.Installments.Length > 36))
            throw new InvalidOperationException("Lending support projection violated its owner contract.");
        var items = rows.Select(row => new ContractItem(row.Number, row.Status, row.Maturity, ExactRial(row.OutstandingRial),
            row.Installments.Select(part => new InstallmentItem(part.Number, part.Status, part.DueDate, ExactRial(part.RemainingRial))).ToArray())).ToArray();
        await AuditAsync(actor, "CustomerLending", id, "Succeeded", ct);
        return new(items, page, rows.Length == LoanPageSize && page < MaximumLoanPage, clock.GetUtcNow());
    }

    private async Task<CustomerSupportProfile?> ResolveAsync(Guid actor, Guid customerId, string action, CancellationToken ct)
    {
        var permitted = customerId != Guid.Empty && scope.ForOperator(actor).Contains(customerId);
        var profile = permitted ? await Bounded(token => customers.FindAsync(customerId, token), ct) : null;
        if (profile?.Id == customerId) return profile;
        await AuditAsync(actor, action, null, permitted ? "NotFound" : "Denied", ct, permitted ? "customer_missing" : "outside_scope");
        return null;
    }

    internal Task AuditAsync(Guid actor, string action, Guid? id, string outcome, CancellationToken ct, string? reason = null) =>
        Bounded(async token =>
        {
            await audit.WriteAsync("Crm", action, id.HasValue ? "Customer" : "Customer360", id ?? Guid.Empty, outcome, reason, actor, token);
            return true;
        }, ct);

    private static RialAmount ExactRial(string amount) => long.TryParse(amount, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
        ? new(value.ToString(CultureInfo.InvariantCulture))
        : throw new InvalidOperationException("Lending support projection returned a non-integer Rial amount.");

    private static async Task<T> Bounded<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        try { return await read(deadline.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException("Customer 360 dependency timed out.");
        }
    }
}
