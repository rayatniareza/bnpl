using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using RY.Orders.Contracts;
using RY.Orders.Infrastructure;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private async Task<(Guid Merchant, Guid Branch, Guid Terminal)> SalesFixture(HttpClient admin, HttpClient seller)
    {
        var id = (await NewMerchant(admin)).GetProperty("id").GetGuid();
        var path = $"{Merchants}/{id}";
        var branch = (await NewBranch(admin, path, "MAIN")).GetProperty("id").GetGuid();
        await Write(admin, $"{path}/branches/{branch}/activate", PhaseThreeReason);
        var terminal = (await Write(admin, $"{path}/terminals", TerminalInput(branch))).GetProperty("id").GetGuid();
        Guid signed = default;
        foreach (var type in new[] { "BusinessLicense", "RepresentativeIdentityDocument", "MerchantAgreement" })
        {
            signed = (await Write(admin, $"{path}/documents", Upload(type))).GetProperty("id").GetGuid();
            await Write(admin, $"{path}/documents/{signed}/approve", PhaseThreeReason);
        }
        var account = (await Write(admin, $"{path}/bank-accounts", new
        {
            accountHolderName = "Test merchant", bankName = "Synthetic", iban = SyntheticIban
        })).GetProperty("id").GetGuid();
        foreach (var action in new[] { "approve", "make-primary" })
            await Write(admin, $"{path}/bank-accounts/{account}/{action}", PhaseThreeReason);
        foreach (var action in new[] { "submit", "verify" }) await Write(admin, $"{path}/{action}", PhaseThreeReason);
        var contract = await Write(admin, $"{path}/contracts", MerchantContractInput(account, signed));
        foreach (var action in new[] { "submit", "approve", "activate" })
            await Write(admin, $"{path}/contracts/{contract.GetProperty("id")}/{action}", PhaseThreeReason);
        await Write(admin, $"{path}/activate", PhaseThreeReason);
        await Write(admin, $"{path}/terminals/{terminal}/activate", PhaseThreeReason);
        var password = Password();
        await MerchantUser(admin, path, "sale-owner", password, "MerchantOwner");
        await Write(seller, $"{MerchantAuth}/login", new { username = "sale-owner", password });
        await Write(seller, $"{MerchantAuth}/change-password", new { currentPassword = password, newPassword = Password() });
        return (id, branch, terminal);
    }

    [Fact]
    public async Task Merchant_client_rotation_and_local_delivery_are_durable()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        using var seller = Browser(MerchantOrigin);
        var (merchant, branch, terminal) = await SalesFixture(admin, seller);
        var route = $"{Portal}/clients?merchantId={merchant}";
        var created = await Write(seller, route, new { terminalId = terminal, scopes = new[] { "create", "read", "webhooks" } });
        var clientId = created.GetProperty("id").GetGuid();
        var credential = created.GetProperty("credential").GetString()!;
        using var integration = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        integration.DefaultRequestHeaders.Authorization = new("Bearer", credential);
        const string integrationBase = "/api/v1/integration";
        using (var subscribe = await integration.PostAsJsonAsync(integrationBase + "/webhooks", new { receiver = "local:ry-test" }))
            Assert.True(subscribe.IsSuccessStatusCode);
        integration.DefaultRequestHeaders.Add("Idempotency-Key", "synthetic-client-order");
        using var response = await integration.PostAsJsonAsync(integrationBase + "/orders", new Invoice(branch, terminal,
            "API-1", "Synthetic client invoice", "120000000", 60));
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<JsonElement>();
        var orderPath = $"{integrationBase}/orders/{order.GetProperty("id")}";
        var delivery = await Check<Guid>("SELECT id FROM orders.webhook_outbox");
        async Task Deliver()
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<LocalWebhook>().Deliver(delivery, default);
        }
        await Task.WhenAll(Deliver(), Deliver());
        await Deliver();
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM orders.delivery_attempts WHERE result='Delivered'"));
        Assert.Equal(1L, await Check<long>("SELECT count(*) FROM orders.local_receipts"));
        var rotated = await Write(seller, $"{Portal}/clients/{clientId}/rotate?merchantId={merchant}");
        using (var stale = await integration.GetAsync(orderPath)) Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        integration.DefaultRequestHeaders.Authorization = new("Bearer", rotated.GetProperty("credential").GetString());
        using (var current = await integration.GetAsync(orderPath)) current.EnsureSuccessStatusCode();
        await Write(seller, $"{Portal}/clients/{clientId}/revoke?merchantId={merchant}");
        using var revoked = await integration.GetAsync(orderPath);
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
    }

    [Fact]
    public async Task Order_item_totals_replay_and_merchant_isolation_are_enforced()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        using var seller = Browser(MerchantOrigin);
        var (merchant, branch, terminal) = await SalesFixture(admin, seller);
        var other = (await NewMerchant(admin, true)).GetProperty("id").GetGuid();
        var route = $"{Portal}/orders?merchantId={merchant}";
        var invoice = new Invoice(branch, terminal, "INV-1", "Synthetic order", null, 60,
            [new("sku-1", "Development item", 2, "61000000", "2000000")]);
        seller.DefaultRequestHeaders.Add("Idempotency-Key", "synthetic-order");
        await Problem(await Send(seller, route, invoice with { AmountRial = "10" }), HttpStatusCode.BadRequest);
        var order = await Write(seller, route, invoice);
        Assert.Equal("120000000", order.GetProperty("grossRial").GetString());
        Assert.Equal("6000000", order.GetProperty("commissionRial").GetString());
        Assert.Equal("114000000", order.GetProperty("merchantNetRial").GetString());
        var token = order.GetProperty("checkoutToken").GetString();
        Assert.Equal(64, token!.Length);
        Assert.Equal(token, (await Write(seller, route, invoice)).GetProperty("checkoutToken").GetString());
        await Problem(await Send(seller, route, invoice with { Description = "changed" }), HttpStatusCode.Conflict);
        var id = order.GetProperty("id");
        await Problem(await seller.GetAsync($"{Portal}/orders/{id}?merchantId={other}"), HttpStatusCode.NotFound);
        var cancelled = await Write(seller, $"{Portal}/orders/{id}/cancel?merchantId={merchant}");
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Null(cancelled.GetProperty("checkoutToken").GetString());
        Assert.Single((await seller.GetFromJsonAsync<JsonElement[]>(route))!);
    }
}
