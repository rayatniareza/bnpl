using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Products.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    private Task<FacilityView> OpenFacility(long limit = 200 * Million, bool revolving = true)
    {
        var customer = Guid.NewGuid();
        facts.Customers[Guid.NewGuid()] = customer;
        var version = Guid.NewGuid();
        facts.Products[version] = new ProductTerms(Guid.NewGuid(), version, "TEST", "Synthetic test product", "PayLater",
            "Individual", "Active", "Active", clock.GetUtcNow().AddDays(-1), null, 1, long.MaxValue, 1, long.MaxValue,
            1, 0, "Monthly", "NextBillingDate", 0, 30, revolving, false, false, true, false, true, Guid.NewGuid(), new());
        return InScope<ICreditActivation, FacilityView>(service => service.ActivateAsync(
            new(Guid.NewGuid(), customer, version, limit, revolving, clock.GetUtcNow().AddDays(30), Guid.NewGuid()), default));
    }

    private Task<FacilityView> ChangeFacility(FacilityView facility, string action, long? amount = null) =>
        InScope<ICapacityOperations, FacilityView>(service => service.Transition(facility.Id, action,
            amount is { } value ? Rial(value) : null, "isolated_test", Guid.NewGuid().ToString("N"), Guid.NewGuid(), default));
}
