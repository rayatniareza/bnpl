using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RY.Organizations.Infrastructure;
using RY.Organizations.Presentation;

namespace RY.Organizations;

public static partial class OrganizationsModule
{
    static partial void RegisterExcel(IServiceCollection services) => ExcelImports.Register(services);
    static partial void MapExcel(IEndpointRouteBuilder app) => ExcelImportEndpoints.MapEndpoints(app);
}
