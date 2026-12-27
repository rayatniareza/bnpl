using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Infrastructure;
using RY.Credit.Presentation;

namespace RY.Credit;

public static partial class CreditModule
{
    public const string Schema = "credit";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<CreditDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ICreditStore>(sp => sp.GetRequiredService<CreditDbContext>());
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ICreditPaymentVerification, UnavailableCreditEvidence>();
        services.TryAddScoped<ICreditRestorationVerification, UnavailableCreditEvidence>();
        services.AddScoped<CapacityEngine>();
        services.AddScoped<ICreditActivation>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICapacityOperations>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditFacilityQuery>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditUtilizationQuery, UtilizationQuery>();
        services.AddScoped<ICreditAvailabilityService>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditReservationService>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditCaptureService>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditRestorationService>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditExposureQuery>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditIntegrityService>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddScoped<ICreditReconciliationQuery>(sp => sp.GetRequiredService<CapacityEngine>());
        services.AddHostedService<CreditExpiryWorker>();
        RegisterApplications(services);
    }

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        MapApplicationEndpoints(endpoints);
        CapacityEndpoints.Map(endpoints);
    }

    static partial void RegisterApplications(IServiceCollection services);
    static partial void MapApplicationEndpoints(IEndpointRouteBuilder endpoints);

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ICreditStore>().InitializeAsync(token);
}
