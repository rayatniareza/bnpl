using System.Text.Json;
using RY.Credit.Contracts;
using RY.Ledger.Contracts;
using RY.Lending.Contracts;
using RY.Merchants.Contracts;
using RY.Orders.Contracts;
using RY.Orders.Domain;
using RY.Products.Contracts;
using RY.Settlement.Contracts;
using RY.Treasury.Contracts;

namespace RY.Orders.Infrastructure;

internal sealed class PurchaseConfirmation(ICreditCaptureService capture, ICreditFacilityQuery facilities,
    IMerchantQueries merchants, IMerchantSales sales, ILoanBook loans, IMerchantPayables payables,
    ILedgerAccountQueryService accounts, IFinancialPartyResolver parties, IFinancialPostingService ledger,
    SalesDesk desk, TimeProvider clock, IPurchaseFunding funding, OrdersDbContext db)
{
    public async Task RecognizeLateReceipt(Purchase order, CancellationToken ct)
    {
        var reference = order.Id.ToString("N");
        var customer = order.CustomerId!.Value;
        var amount = order.ImmediateRial!.Value;
        var released = await capture.ResolveLateReceiptAsync(new(order.ReservationId!.Value, customer, reference,
            order.IntentId?.ToString("N"), $"late:{reference}"), ct);
        if (released.Status != "Expired" || released.DrawId is not null) throw new OrderError("order.release_required");
        var buyer = await parties.ResolveAsync("Orders", "Customer", customer.ToString("N"), $"C-{customer:N}", ct);
        var clearing = await accounts.FindAsync("1120", ct) ?? throw new OrderError("order.account_missing");
        var payable = await accounts.FindAsync("2120", ct) ?? throw new OrderError("order.account_missing");
        var journal = await ledger.PostAsync(new("Orders", "LatePaymentRefundDue", reference, $"late:{reference}",
            SalesDesk.BusinessDate(clock.GetUtcNow()), "IRR", "Verified development payment after checkout deadline",
            [new(clearing.Id, "Debit", new(amount)), new(payable.Id, "Credit", new(amount), buyer.Id)]), ct);
        db.Add(new Refund { OrderId = order.Id, Key = Refunds.LateReceiptKey, Reason = "Verified after checkout deadline",
            Simulation = "success", Gross = amount, Cash = amount, JournalId = journal.JournalEntryId,
            CreatedAtUtc = clock.GetUtcNow(), Status = "CashApproval" });
        order.Transition(Phase.LatePaymentRefundDue);
        await desk.Record(order, null, "LatePaymentRefundDue", ct);
    }

    public async Task Apply(Purchase order, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var date = SalesDesk.BusinessDate(now);
        var purchaseDate = SalesDesk.BusinessDate(order.AcceptedAtUtc ?? throw new OrderError("order.missing_acceptance"));
        var reference = order.Id.ToString("N");
        var customer = order.CustomerId!.Value;
        var principal = order.PrincipalRial!.Value;
        var immediate = order.ImmediateRial!.Value;
        var agreement = JsonSerializer.Deserialize<MerchantContract>(order.AgreementJson)!;
        var product = JsonSerializer.Deserialize<ProductTerms>(order.ProductJson ?? throw new OrderError("order.missing_terms"))
            ?? throw new OrderError("order.invalid_terms");
        await merchants.LockForCreditEligibilityAsync(order.MerchantId, ct);
        var current = await sales.QuoteAsync(order.MerchantId, order.BranchId, order.TerminalId, date, order.GrossRial, ct);
        var facility = await facilities.GetAsync(order.FacilityId!.Value, customer, ct);
        if (current is null || current.Agreement.ContractId != agreement.ContractId || facility is not { Status: "Active" } ||
            facility.ProductVersionId != product.VersionId || facility.ExpiresAtUtc <= now || order.AcceptedAtUtc is null ||
            order.ExpiresAtUtc <= now) throw new OrderError("order.recovery_required");

        var captured = await capture.CaptureAsync(new(order.ReservationId!.Value, customer, reference,
            order.IntentId?.ToString("N"), $"capture:{reference}"), ct);
        if (captured.Status != "Captured" || captured.DrawId is not { } draw || captured.FacilityId != facility.Id ||
            captured.MerchantId != order.MerchantId || captured.ProductVersionId != product.VersionId)
            throw new OrderError("order.capture_mismatch");
        var loan = await loans.OpenAsync(new(order.Id, customer, order.MerchantId, facility.Id, draw, facility.OrganizationId,
            order.GrossRial, principal, product, purchaseDate), ct);
        await funding.AllocateAsync(order.Id, order.MerchantNetRial, date, ct);
        var buyer = await parties.ResolveAsync("Orders", "Customer", customer.ToString("N"), $"C-{customer:N}", ct);
        var merchant = await parties.ResolveAsync("Orders", "Merchant", order.MerchantId.ToString("N"), $"M-{order.MerchantId:N}", ct);
        var lines = new List<PostingLine>();
        async Task Add(string code, string side, long amount, Guid? party = null)
        {
            if (amount == 0) return;
            var account = await accounts.FindAsync(code, ct) ?? throw new OrderError("order.account_missing");
            lines.Add(new(account.Id, side, new(amount), party, BusinessReferenceType: "Order", BusinessReferenceId: reference));
        }
        await Add("1210", "Debit", principal, buyer.Id);
        await Add("1120", "Debit", immediate);
        await Add("2110", "Credit", order.MerchantNetRial, merchant.Id);
        await Add("2220", "Credit", order.CommissionRial);
        var journal = await ledger.PostAsync(new("Orders", "PurchaseConfirmed", reference, $"purchase:{reference}",
            date, "IRR", order.Number, lines), ct);
        await payables.AccrueAsync(new(order.Id, order.MerchantId, order.BranchId, journal.JournalEntryId,
            date, agreement, order.GrossRial, order.CommissionRial, order.MerchantNetRial), ct);
        order.Confirm(journal.JournalEntryId, loan, draw, now);
        await desk.Record(order, null, "PurchaseConfirmed", ct);
    }
}
