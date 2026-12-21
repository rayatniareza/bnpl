using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Infrastructure;
using RY.Credit.Presentation;
using RY.Risk.Contracts;

namespace RY.Credit;

public static partial class CreditModule
{
    static partial void RegisterApplications(IServiceCollection services)
    {
        services.AddSingleton(sp => new CreditApplicationMode(sp.GetRequiredService<IHostEnvironment>().IsDevelopment()));
        services.AddScoped<IApplicationStore, CreditApplicationPersistence>();
        services.AddScoped<ApplicationEligibility>();
        services.AddScoped<IRiskSimulationFactsProvider>(sp => sp.GetRequiredService<ApplicationEligibility>());
        services.AddScoped<CreditApplicationWorkflow>();
        services.AddScoped<ICreditApplicationService>(sp => sp.GetRequiredService<CreditApplicationWorkflow>());
    }

    static partial void MapApplicationEndpoints(IEndpointRouteBuilder endpoints) => CreditApplicationEndpoints.Map(endpoints);
}
