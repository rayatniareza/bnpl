using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Crm.Application;
using RY.Crm.Infrastructure;
using RY.Crm.Presentation;

namespace RY.Crm;

public static class CrmModule
{
    public const string Schema = "crm";

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<CrmDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ICustomerAccessScope, ConfiguredCustomerAccess>();
        services.AddScoped<IEligibleTicketOperator, EligibleTicketOperator>();
        services.AddScoped<EfTicketStore>();
        services.AddScoped<ITicketStore>(sp => sp.GetRequiredService<EfTicketStore>());
        services.AddScoped<ICustomerConversationStore>(sp => sp.GetRequiredService<EfTicketStore>());
        services.AddScoped<TicketCommands>();
        services.AddScoped<TicketQueries>();
        services.AddScoped<CustomerConversations>();
        services.AddScoped<Customer360Queries>();
        services.AddScoped<IValidator<CustomerLookupRequest>, CustomerLookupValidator>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<CrmDbContext>().Database.MigrateAsync(token);

    public static void MapEndpoints(IEndpointRouteBuilder app)
    {
        Customer360Endpoints.Map(app);
        TicketEndpoints.Map(app);
        CustomerSupportEndpoints.Map(app);
    }
}
