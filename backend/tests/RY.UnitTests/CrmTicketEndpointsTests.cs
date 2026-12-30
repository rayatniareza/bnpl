using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using RY.Crm;

namespace RY.UnitTests;

public class CrmTicketEndpointsTests
{
    [Fact]
    public async Task Admin_routes_materialize_without_connecting_to_postgres()
    {
        var builder = WebApplication.CreateBuilder([]);
        CrmModule.Register(builder.Services, "Host=127.0.0.1;Port=1;Database=design_only;Username=design_only");
        await using var app = builder.Build();
        CrmModule.MapEndpoints(app);
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToArray();
        var tickets = routes.Where(route => route.RoutePattern.RawText!.StartsWith("/api/v1/admin/crm/tickets", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(tickets);
        Assert.All(tickets, route =>
        {
            var policies = route.Metadata.GetOrderedMetadata<IAuthorizeData>();
            Assert.Contains(policies, policy => policy.Policy == "Admin");
            Assert.Contains(policies, policy => policy.Policy == "crm.tickets.read");
        });
        var customer = routes.Where(route => route.RoutePattern.RawText!.StartsWith("/api/v1/customers/me/support/", StringComparison.Ordinal)).ToArray();
        Assert.Equal(6, customer.Length);
        Assert.All(customer, route => Assert.Equal("Customer", Assert.Single(route.Metadata.GetOrderedMetadata<IAuthorizeData>()).Policy));
        Assert.All(routes.Except(customer), route => Assert.StartsWith("/api/v1/admin/crm/", route.RoutePattern.RawText));

        AssertEndpoint("dashboard", "GET", "Admin", "crm.tickets.read");
        AssertEndpoint("tickets/customer-lookup", "POST", "Admin", "crm.tickets.read", "crm.tickets.create");
        AssertEndpoint("tickets/{id:guid}/assignee-options", "GET", "Admin", "crm.tickets.read", "crm.tickets.assign");

        void AssertEndpoint(string path, string method, params string[] policies)
        {
            var endpoint = Assert.Single(routes, route => route.RoutePattern.RawText == $"/api/v1/admin/crm/{path}");
            Assert.Equal(new[] { method }, endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
            Assert.Equal(policies.Order(), endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(x => x.Policy).Order());
        }
    }
}
