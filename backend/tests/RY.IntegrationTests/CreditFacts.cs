using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RY.Credit.Contracts;
using RY.Customers.Contracts;
using RY.Merchants.Contracts;
using RY.Organizations.Contracts;
using RY.Products.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    private static readonly Guid TestMerchant = new("7e491584-6810-4b54-a387-f1a545de10ba");

    // Only upstream facts and future payment/lending evidence are substituted. Credit writes remain real.
    private sealed class CreditFacts : ICustomerCreditLookup, IMerchantQueries, IOrganizationQueries,
        IProductCatalogQuery, ICreditRestorationVerification, ICreditPaymentVerification
    {
        public readonly ConcurrentDictionary<Guid, ProductTerms> Products = new();
        public readonly ConcurrentDictionary<Guid, Guid> Customers = new();
        public readonly ConcurrentDictionary<Guid, (Guid Customer, EligibleProgramConfiguration Program)> Employees = new();
        public readonly ConcurrentDictionary<Guid, long> Ceilings = new();
        public readonly ConcurrentDictionary<Guid, byte> Suspended = new();
        public Action? OnLockedCustomerLookup { get; set; }

        public void Register(IServiceCollection services)
        {
            Replace<ICustomerCreditLookup>();
            Replace<IMerchantQueries>();
            Replace<IOrganizationQueries>();
            Replace<IProductCatalogQuery>();
            Replace<ICreditRestorationVerification>();
            Replace<ICreditPaymentVerification>();
            void Replace<T>() where T : class
            {
                services.RemoveAll<T>();
                services.AddSingleton((T)(object)this);
            }
        }

        public Task<CustomerCreditProfile?> GetForIdentityAsync(Guid identityId, CancellationToken ct) =>
            GetForCustomerAsync(Customers.GetValueOrDefault(identityId), false, ct);

        public Task<CustomerCreditProfile?> GetForCustomerAsync(Guid customerId, bool lockCurrent, CancellationToken ct)
        {
            if (lockCurrent) OnLockedCustomerLookup?.Invoke();
            return Task.FromResult<CustomerCreditProfile?>(Customers.Values.Contains(customerId)
                ? new(customerId, "TEST", "Synthetic", "Customer", "Active", "Approved", true) : null);
        }

        public Task<IReadOnlyList<ProductTerms>> ListEffectiveAsync(DateTimeOffset at, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ProductTerms>>(Products.Values.ToArray());

        public Task<ProductTerms?> GetVersionAsync(Guid versionId, CancellationToken ct) =>
            Task.FromResult(Products.GetValueOrDefault(versionId));

        public Task<CreditPaymentOutcome?> VerifyAsync(CaptureCredit command, long immediatePaymentRial, CancellationToken ct) =>
            Task.FromResult<CreditPaymentOutcome?>(immediatePaymentRial == 0 ? CreditPaymentOutcome.Confirmed : null);

        public Task<bool> VerifyAsync(RestoreCredit command, bool isDrawReversal, CancellationToken ct) =>
            Task.FromResult(!isDrawReversal && command.PrincipalRial > 0);

        public Task<MerchantSummary?> GetMerchantSummary(Guid merchantId, CancellationToken ct) =>
            Task.FromResult<MerchantSummary?>(new(merchantId, "TEST", "Synthetic merchant", "Individual", "Online", Guid.Empty));

        public Task<MerchantOperationalStatus?> GetMerchantOperationalStatus(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
            Task.FromResult<MerchantOperationalStatus?>(new(merchantId, "Active", true));

        public Task<MerchantBranchStatus?> GetBranchStatus(Guid merchantId, Guid branchId, DateOnly businessDate, CancellationToken ct) =>
            Task.FromResult<MerchantBranchStatus?>(null);

        public Task<MerchantTerminalStatus?> GetTerminalStatus(Guid merchantId, Guid terminalId, DateOnly businessDate, CancellationToken ct) =>
            Task.FromResult<MerchantTerminalStatus?>(null);

        public Task<MerchantContract?> GetApplicableMerchantContract(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
            Task.FromResult<MerchantContract?>(null);

        public Task<MerchantCommission?> GetCommissionConfiguration(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
            Task.FromResult<MerchantCommission?>(null);

        public Task<MerchantSettlement?> GetSettlementConfiguration(Guid merchantId, DateOnly businessDate, CancellationToken ct) =>
            Task.FromResult<MerchantSettlement?>(null);

        public Task<OrganizationSummary?> GetOrganizationSummary(Guid organizationId, CancellationToken ct) =>
            Task.FromResult<OrganizationSummary?>(Ceilings.ContainsKey(organizationId) ? new(organizationId, "TEST", "Synthetic organization") : null);

        public Task<OrganizationOperationalStatus?> GetOrganizationOperationalStatus(Guid organizationId, CancellationToken ct) =>
            Task.FromResult<OrganizationOperationalStatus?>(Ceilings.ContainsKey(organizationId)
                ? new(organizationId, Suspended.ContainsKey(organizationId) ? "Suspended" : "Active", "Verified", !Suspended.ContainsKey(organizationId))
                : null);

        public Task<ImmutableArray<EmployeeMembershipStatus>> GetCustomerMemberships(Guid customerId, CancellationToken ct) =>
            Task.FromResult(Employees.Values.Where(x => x.Customer == customerId)
                .Select(x => Membership(x.Customer, x.Program)).ToImmutableArray());

        public Task<EmployeeMembershipStatus?> GetEmployeeMembershipStatus(Guid organizationId, Guid membershipId, CancellationToken ct) =>
            Task.FromResult<EmployeeMembershipStatus?>(Employees.TryGetValue(membershipId, out var employee)
                && employee.Program.OrganizationId == organizationId ? Membership(employee.Customer, employee.Program) : null);

        private static EmployeeMembershipStatus Membership(Guid customer, EligibleProgramConfiguration program) =>
            new(program.OrganizationId, program.MembershipId, customer, "Active", "Linked", program.EffectiveFrom, null);

        public Task<OrganizationContractSnapshot?> GetApplicableOrganizationContract(Guid organizationId, DateOnly effectiveOn, CancellationToken ct)
        {
            var program = Employees.Values.FirstOrDefault(e => e.Program.OrganizationId == organizationId).Program;
            return Task.FromResult<OrganizationContractSnapshot?>(program is null ? null : new(organizationId,
                program.OrganizationContractId, "TEST", 1, program.EffectiveFrom, null, 100,
                Ceilings[organizationId], 500 * Million, "None", "Employee", "Operator"));
        }

        public Task<ImmutableArray<EligibleProgramConfiguration>> GetEligibleProgramConfigurations(Guid organizationId,
            Guid customerId, DateOnly effectiveOn, CancellationToken ct) =>
            Task.FromResult(Employees.Values.Where(e => e.Customer == customerId && e.Program.OrganizationId == organizationId
                && !Suspended.ContainsKey(organizationId)).Select(e => e.Program).ToImmutableArray());

        public Task LockForCreditEligibilityAsync(Guid organizationId, CancellationToken ct) => Task.CompletedTask;
    }
}
