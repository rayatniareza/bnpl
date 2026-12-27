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
        services.AddScoped<LoanBook>();
        services.AddScoped<IInstallmentRegister, InstallmentRegister>();
        services.AddScoped<ILoanBook>(sp => sp.GetRequiredService<LoanBook>());
        services.AddScoped<IDuePrincipalQuery>(sp => sp.GetRequiredService<LoanBook>());
        services.AddScoped<Repayments>();
        services.AddScoped<IRepayments>(sp => sp.GetRequiredService<Repayments>());
        services.AddScoped<RY.Credit.Contracts.ICreditRestorationVerification>(sp => sp.GetRequiredService<Repayments>());
        services.AddHostedService<RepaymentWorker>();
    }

    public static Task MigrateAsync(IServiceProvider scope, CancellationToken token) =>
        scope.GetRequiredService<ILendingStore>().InitializeAsync(token);
}
