using RY.Customers;
using RY.Audit;
using RY.Identity;
using RY.Merchants;
using RY.Organizations;

namespace RY.Api;

internal sealed record ModuleInfo(string Name, string Schema, string Status);

internal static class ModuleRegistry
{
    private static readonly string[] Planned =
    [
        "Products", "Credit", "Risk", "Orders", "Payments",
        "Lending", "Ledger", "Settlement", "Treasury", "Reconciliation", "Collections",
        "Notifications", "Reporting"
    ];

    public static readonly ModuleInfo[] All =
    [
        new("Identity", IdentityModule.Schema, "Foundation"),
        new("Customers", CustomersModule.Schema, "Foundation"),
        new("Audit", AuditModule.Schema, "Foundation"),
        new("Merchants", MerchantsModule.Schema, "Foundation"),
        new("Organizations", OrganizationsModule.Schema, "Foundation"),
        .. Planned.Select(name => new ModuleInfo(name, name.ToLowerInvariant(), "Planned"))
    ];

    public static void Register(IServiceCollection services, string postgres)
    {
        AuditModule.Register(services, postgres);
        IdentityModule.Register(services, postgres);
        CustomersModule.Register(services, postgres);
        MerchantsModule.Register(services, postgres);
        OrganizationsModule.Register(services, postgres);
    }

    public static async Task MigrateAsync(IServiceProvider provider, IHostEnvironment environment, CancellationToken token)
    {
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("--migrate requires Development.");
        await using var scope = provider.CreateAsyncScope();
        await AuditModule.MigrateAsync(scope.ServiceProvider, token);
        await IdentityModule.MigrateAsync(scope.ServiceProvider, token);
        await CustomersModule.MigrateAsync(scope.ServiceProvider, token);
        await MerchantsModule.MigrateAsync(scope.ServiceProvider, token);
        await OrganizationsModule.MigrateAsync(scope.ServiceProvider, token);
    }
}
