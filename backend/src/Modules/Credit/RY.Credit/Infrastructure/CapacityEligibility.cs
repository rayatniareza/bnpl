using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Organizations.Contracts;
using RY.Products.Contracts;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine
{
    private sealed record Rules(ProductTerms Product, EligibleProgramConfiguration? Program, OrganizationContractSnapshot? Agreement);

    private async Task<Rules> CurrentRules(CreditFacility f, bool guarded, CancellationToken ct, Guid? merchant = null,
        Guid? terminal = null, long? purchase = null)
    {
        if (guarded && f.OrganizationId is { } organization) await organizations.LockForCreditEligibilityAsync(organization, ct);
        var customer = await customers.GetForCustomerAsync(f.CustomerId, guarded, ct);
        if (customer is not { Status: "Active" }) throw Error("customer_ineligible");
        var product = await catalog.GetVersionAsync(f.ProductVersionId, ct) ?? throw Error("product_ineligible");
        if (guarded && merchant is { } merchantId) await merchants.LockForCreditEligibilityAsync(merchantId, ct);
        var now = Now;
        var day = BusinessDate(now);
        EligibleProgramConfiguration? program = null;
        OrganizationContractSnapshot? agreement = null;
        if (f.OrganizationId is { } org)
        {
            if (await organizations.GetOrganizationOperationalStatus(org, ct) is not { Operational: true })
                throw Error("organization_ineligible");
            agreement = await organizations.GetApplicableOrganizationContract(org, day, ct);
            program = (await organizations.GetEligibleProgramConfigurations(org, f.CustomerId, day, ct))
                .SingleOrDefault(x => x.ProgramId == f.OrganizationProgramId && x.MembershipId == f.EmployeeMembershipId &&
                    x.OrganizationContractId == f.OrganizationContractId);
            if (program is null || agreement is null || agreement.ContractId != f.OrganizationContractId)
                throw Error("organization_ineligible");
        }
        bool? merchantActive = null;
        Guid? category = null;
        if (merchant is { } id)
        {
            var summary = await merchants.GetMerchantSummary(id, ct);
            var status = await merchants.GetMerchantOperationalStatus(id, day, ct);
            merchantActive = summary is not null && status is { Operational: true };
            category = summary?.CategoryId;
            if (terminal is { } terminalId)
                merchantActive = merchantActive == true && (await merchants.GetTerminalStatus(id, terminalId, day, ct)) is { Operational: true };
        }
        var result = eligibility.Evaluate(product, new ProductEligibilityFacts(FacilityType(f), now,
            customer.HasApprovedVerification && customer.KycStatus == "Approved", program is not null,
            f.OrganizationProgramId, merchant, merchantActive, category, purchase, f.ExpiresAtUtc));
        if (!result.Eligible) throw Error("purchase_ineligible");
        return new Rules(product, program, agreement);
    }

    private long? ConfiguredCeiling(string dimension, Guid id)
    {
        var scoped = settings.GetValue<long?>($"Credit:Ceilings:{dimension}:{id:D}");
        return scoped ?? settings.GetValue<long?>($"Credit:Ceilings:{dimension}:Default");
    }

    // Commitments exclude closed, expired and naturally expired facilities. Actual exposure includes all obligations.
    private IQueryable<CreditFacility> Committed(IQueryable<CreditFacility> rows, DateTimeOffset now) =>
        rows.Where(x => x.Status != FacilityStatus.Closed && x.Status != FacilityStatus.Expired &&
            (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now));

    private static async Task<decimal> Exposure(IQueryable<CreditFacility> rows, CancellationToken ct) =>
        await rows.SumAsync(x => (decimal)x.UtilizedAmountRial + x.ReservedAmountRial, ct);

    private async Task<long> Headroom(CreditFacility f, Rules rules, CancellationToken ct)
    {
        var raw = f.Position.Available(f.IsRevolving);
        long available = raw;
        var customerCeiling = ConfiguredCeiling("CustomerExposure", f.CustomerId);
        if (customerCeiling is { } customer)
            available = Remaining(available, customer, await Exposure(db.Facilities.Where(x => x.CustomerId == f.CustomerId), ct));
        if (rules.Program is { } program && rules.Agreement is { } agreement)
        {
            available = Remaining(available, program.AggregateProgramCeilingRial,
                await Exposure(db.Facilities.Where(x => x.OrganizationProgramId == f.OrganizationProgramId), ct));
            // A successor agreement cannot ignore outstanding obligations incurred under its predecessor.
            available = Remaining(available, agreement.AggregateExposureCeilingRial,
                await Exposure(db.Facilities.Where(x => x.OrganizationId == f.OrganizationId), ct));
        }
        return available;
    }

    private static long Remaining(long available, long ceiling, decimal used) => (long)Math.Clamp(ceiling - used, 0, available);

    private async Task CheckAllocation(CreditFacility f, long requested, Rules rules, CancellationToken ct)
    {
        if (requested < rules.Product.MinimumCreditLimitRial || requested > rules.Product.MaximumCreditLimitRial)
            throw Error("product_limit_exceeded");
        var rows = Committed(db.Facilities.Where(x => x.Id != f.Id), Now);
        if (ConfiguredCeiling("CustomerAllocation", f.CustomerId) is { } customerCeiling &&
            await rows.Where(x => x.CustomerId == f.CustomerId).SumAsync(x => (decimal)x.CreditLimitRial, ct) + requested > customerCeiling)
            throw Error("customer_allocation_exceeded");
        if (rules.Program is { } program && rules.Agreement is { } agreement)
        {
            var cap = Math.Min(program.MaximumEmployeeCeilingRial,
                program.ConfiguredEmployeeCeilingRial ?? Math.Min(program.DefaultEmployeeCeilingRial, agreement.DefaultEmployeeCeilingRial));
            if (await rows.Where(x => x.OrganizationId == f.OrganizationId && x.EmployeeMembershipId == f.EmployeeMembershipId)
                    .SumAsync(x => (decimal)x.CreditLimitRial, ct) + requested > cap)
                throw Error("employee_allocation_exceeded");
        }
    }

    private static CreditFacility NewFacility(ActivateFacility command, DateTimeOffset now)
    {
        var corporateIds = new[] { command.OrganizationId, command.EmployeeMembershipId, command.OrganizationProgramId, command.OrganizationContractId };
        if (command.ApplicationId == Guid.Empty || command.CustomerId == Guid.Empty || command.ProductVersionId == Guid.Empty ||
            command.ActorId == Guid.Empty || command.LimitRial <= 0 || command.ExpiresAtUtc <= now ||
            corporateIds.Any(x => x == Guid.Empty) || !(corporateIds.All(x => x.HasValue) || corporateIds.All(x => !x.HasValue))) throw Invalid();
        var id = Guid.NewGuid();
        return new CreditFacility { Id = id, FacilityNumber = $"RY-CL-{id:N}", CustomerId = command.CustomerId,
            ProductVersionId = command.ProductVersionId, SourceApplicationId = command.ApplicationId,
            OrganizationId = command.OrganizationId, EmployeeMembershipId = command.EmployeeMembershipId,
            OrganizationProgramId = command.OrganizationProgramId, OrganizationContractId = command.OrganizationContractId,
            IsRevolving = command.IsRevolving, ExpiresAtUtc = command.ExpiresAtUtc?.ToUniversalTime(), Status = FacilityStatus.PendingActivation,
            CreatedAtUtc = now, ActivatedAtUtc = now };
    }

    public async Task CheckAllocationAsync(ActivateFacility command, CancellationToken ct)
    {
        MutationAllowed();
        if (!TransactionCurrent()) throw new InvalidOperationException("Allocation preflight requires an ambient transaction.");
        var f = NewFacility(command, Now);
        var rules = await CurrentRules(f, true, ct);
        await LockScopes(f, ct);
        await CheckAllocation(f, command.LimitRial, rules, ct);
    }

    public Task<FacilityView> ActivateAsync(ActivateFacility command, CancellationToken ct)
    {
        MutationAllowed();
        return Operation<FacilityView>("application.activate", command.ApplicationId.ToString("N"), null, command, async () =>
        {
            var now = Now;
            var f = NewFacility(command, now);
            var rules = await CurrentRules(f, true, ct);
            await LockScopes(f, ct);
            if (rules.Product.IsRevolving != command.IsRevolving) throw Error("product_terms_mismatch");
            await CheckAllocation(f, command.LimitRial, rules, ct);
            db.Facilities.Add(f);
            await Move(f, f.Position with { Limit = command.LimitRial, Status = FacilityStatus.Active }, "FacilityActivated", command.LimitRial,
                "CreditApplications", command.ApplicationId.ToString("N"), command.ApplicationId.ToString("N"), "application_approved", command.ActorId, now, ct);
            return View(f, await Headroom(f, rules, ct));
        }, ct);
    }

    private async Task<long> Spendable(CreditFacility f, CancellationToken ct)
    {
        _ = f.Position.Available(f.IsRevolving);
        if (f.Status != FacilityStatus.Active || f.ExpiresAtUtc <= Now) return 0;
        Rules rules;
        try { rules = await CurrentRules(f, false, ct); }
        catch (CreditOperationException) { return 0; }
        return await Headroom(f, rules, ct);
    }
}
