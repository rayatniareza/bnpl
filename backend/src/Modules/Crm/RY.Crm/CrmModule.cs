using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Crm.Application;
using RY.Crm.Infrastructure;
using RY.Crm.Presentation;

namespace RY.Crm;

public static class CrmModule
{
    public static void Register(IServiceCollection services)
    {
        services.AddScoped<ICustomerAccessScope, ConfiguredCustomerAccess>();
        services.AddScoped<Customer360Queries>();
        services.AddScoped<IValidator<CustomerLookupRequest>, CustomerLookupValidator>();
    }

    public static void MapEndpoints(IEndpointRouteBuilder app) => Customer360Endpoints.Map(app);
}
