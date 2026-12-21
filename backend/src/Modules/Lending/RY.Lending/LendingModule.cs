using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RY.Lending.Application;
using RY.Lending.Infrastructure;
using RY.Lending.Contracts;

namespace RY.Lending;

public static class LendingModule
{
    public const string Schema = "lending";
    public static void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app) => Presentation.LoanEndpoints.Map(app);

    public static void Register(IServiceCollection services, string postgres)
    {
        services.AddDbContext<LendingDbContext>(options => options.UseNpgsql(postgres,
            db => db.MigrationsHistoryTable("migration_history", Schema)));
        services.AddScoped<ILendingStore>(sp => sp.GetRequiredService<LendingDbContext>());
        services.AddSingleton<IInstallmentSchedule, Schedule>();
        services.AddScoped<ILoanBook, LoanBook>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ILendingStore>().InitializeAsync(token);
}
