using RY.Products.Contracts;
using RY.Risk.Contracts;

namespace RY.Products.Application;

internal static class ProductReferenceData
{
    public static async Task SeedAsync(IProductsStore store, CancellationToken ct)
    {
        var epoch = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await Add(1, "RY-BNPL-4", "اعتبار خرید چهارقسطی", "PayInFour", "Individual", 4, 2500, true);
        await Add(2, "RY-BNPL-CORP-4", "اعتبار چهارقسطی سازمانی", "PayInFour", "Corporate", 4, 2500, true);
        await Add(3, "RY-PAY-LATER", "اعتبار پایان ماه", "PayLater", "Individual", 1, 0, false);
        await Add(4, "RY-BNPL-2", "اعتبار خرید دوقسطی", "PayInTwo", "Individual", 2, 5000, false);

        async Task Add(int sequence, string code, string name, string type, string segment, int count, int bps, bool active)
        {
            var id = Guid.Parse($"a74b575f-9f31-41fd-bdc3-2300245ca00{sequence}");
            var v = Guid.Parse($"a74b575f-9f31-41fd-bdc3-2300245cb00{sequence}");
            var state = active ? "Active" : "Draft";
            var terms = new ProductTerms(id, v, code, name, type, segment, state, state, epoch, null,
                1_000_000, 200_000_000, 10_000, 300_000_000, count, bps, "Monthly", bps == 0 ? "NextBillingDate" : "AtPurchase",
                0, 365, active, true, true, true, segment == "Corporate", true, DevelopmentRiskReferences.DefaultPolicyVersionId,
                new([], [], [], [], []));
            await store.InsertAsync(new(id, code, name, "Development reference terms", type, segment, state, 1, epoch, epoch,
                [new(v, 1, state, Guid.Empty, null, active ? epoch : null, terms)]), ct);
        }
    }
}
