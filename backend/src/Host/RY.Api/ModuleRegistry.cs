using RY.Customers;
using RY.Audit;
using RY.Identity;
using RY.Merchants;
using RY.Organizations;
using RY.Ledger;
using RY.Products;
using RY.Risk;
using RY.Credit;
using RY.Payments;
using RY.Orders;
using RY.Lending;
using RY.Settlement;
using RY.Treasury;
using RY.Reconciliation;
using RY.Notifications;
using RY.Collections;
using RY.Crm;

namespace RY.Api;

internal sealed record ModuleInfo(string Name, string Schema, string Status);

internal static class ModuleRegistry
{
    private static readonly string[] Planned =
    [
        "Reporting"
    ];

    public static readonly ModuleInfo[] All =
    [
        new("Identity", IdentityModule.Schema, "Foundation"),
        new("Customers", CustomersModule.Schema, "Foundation"),
        new("Audit", AuditModule.Schema, "Foundation"),
        new("Merchants", MerchantsModule.Schema, "Foundation"),
        new("Organizations", OrganizationsModule.Schema, "Foundation"),
        new("Ledger", LedgerModule.Schema, "Foundation"),
        new("Products", ProductsModule.Schema, "Foundation"),
        new("Risk", RiskModule.Schema, "Foundation"),
        new("Credit", CreditModule.Schema, "Foundation"),
        new("Payments", PaymentsModule.Schema, "Foundation"),
        new("Orders", OrdersModule.Schema, "Foundation"),
        new("Lending", LendingModule.Schema, "Foundation"),
        new("Settlement", SettlementModule.Schema, "Foundation"),
        new("Treasury", TreasuryModule.Schema, "Foundation"),
        new("Reconciliation", ReconciliationModule.Schema, "Foundation"),
        new("Notifications", NotificationsModule.Schema, "Foundation"),
        new("Collections", CollectionsModule.Schema, "Foundation"),
        new("Crm", CrmModule.Schema, "Foundation"),
        .. Planned.Select(name => new ModuleInfo(name, name.ToLowerInvariant(), "Planned"))
    ];

    public static void Register(IServiceCollection services, string postgres)
    {
        AuditModule.Register(services, postgres);
        IdentityModule.Register(services, postgres);
        CustomersModule.Register(services, postgres);
        MerchantsModule.Register(services, postgres);
        OrganizationsModule.Register(services, postgres);
        LedgerModule.Register(services, postgres);
        ProductsModule.Register(services, postgres);
        RiskModule.Register(services, postgres);
        CreditModule.Register(services, postgres);
        PaymentsModule.Register(services, postgres);
        OrdersModule.Register(services, postgres);
        LendingModule.Register(services, postgres);
        SettlementModule.Register(services, postgres);
        TreasuryModule.Register(services, postgres);
        ReconciliationModule.Register(services, postgres);
        NotificationsModule.Register(services, postgres);
        CollectionsModule.Register(services, postgres);
        CrmModule.Register(services, postgres);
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
        await LedgerModule.MigrateAsync(scope.ServiceProvider, token);
        await ProductsModule.MigrateAsync(scope.ServiceProvider, token);
        await RiskModule.MigrateAsync(scope.ServiceProvider, token);
        await CreditModule.MigrateAsync(scope.ServiceProvider, token);
        await PaymentsModule.MigrateAsync(scope.ServiceProvider, token);
        await OrdersModule.MigrateAsync(scope.ServiceProvider, token);
        await LendingModule.MigrateAsync(scope.ServiceProvider, token);
        await SettlementModule.MigrateAsync(scope.ServiceProvider, token);
        await TreasuryModule.MigrateAsync(scope.ServiceProvider, token);
        await ReconciliationModule.MigrateAsync(scope.ServiceProvider, token);
        await NotificationsModule.MigrateAsync(scope.ServiceProvider, token);
        await CollectionsModule.MigrateAsync(scope.ServiceProvider, token);
        await CrmModule.MigrateAsync(scope.ServiceProvider, token);
    }
}
