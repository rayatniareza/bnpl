using System.Reflection;
using NetArchTest.Rules;
using RY.SharedKernel;

namespace RY.ArchitectureTests;

public class Boundaries
{
    private static readonly Assembly Host = typeof(Program).Assembly;
    private static readonly Assembly Kernel = typeof(Money).Assembly;
    private static readonly Assembly Images = Assembly.Load("RY.DocumentImages");
    private static readonly Assembly[] Modules = Directory.GetFiles(AppContext.BaseDirectory, "RY.*.dll")
        .Where(path => !Path.GetFileName(path).Contains("Tests"))
        .Select(Assembly.LoadFrom).Except([Host, Kernel, Images]).ToArray();
    private static readonly string[] ImplementedModules =
        ["RY.Identity", "RY.Customers", "RY.Audit", "RY.Merchants", "RY.Organizations", "RY.Ledger", "RY.Products", "RY.Risk", "RY.Credit", "RY.Payments", "RY.Orders", "RY.Lending", "RY.Settlement", "RY.Treasury", "RY.Reconciliation", "RY.Notifications", "RY.Collections", "RY.Crm"];

    private static void Forbid(Assembly assembly, string source, params string[] forbidden)
    {
        var types = Types.InAssembly(assembly).That().ResideInNamespace(source);
        Assert.NotEmpty(types.GetTypes());
        var result = types.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Domain_and_application_are_independent_of_adapters()
    {
        foreach (var required in ImplementedModules)
            Assert.Contains(Modules, m => m.GetName().Name == required);
        foreach (var module in Modules)
        {
            var name = module.GetName().Name!;
            string[] adapters = [$"{name}.Infrastructure", $"{name}.Presentation", "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore", "System.Net.Http", "Npgsql", "RY.Api"];
            Forbid(module, $"{name}.Domain", [.. adapters, "RY.DocumentImages", $"{name}.Application",
                .. Modules.Except([module]).Select(m => m.GetName().Name!)]);
            Forbid(module, $"{name}.Application", adapters);
            if (module.GetExportedTypes().Any(t => t.Namespace == $"{name}.Contracts"))
                Forbid(module, $"{name}.Contracts", [.. adapters, $"{name}.Domain", $"{name}.Application"]);
            Assert.All(module.GetExportedTypes(), type => Assert.True(
                type.Namespace == $"{name}.Contracts" || type.Namespace!.StartsWith($"{name}.Contracts.") ||
                type.FullName == $"{name}.{name.Split('.').Last()}Module", type.FullName));
        }
    }

    [Fact]
    public void Modules_may_only_reference_other_modules_contracts()
    {
        foreach (var module in Modules)
        {
            string[] allowed = module.GetName().Name switch
            {
                "RY.Identity" => ["RY.Audit", "RY.Notifications"],
                "RY.Customers" => ["RY.Identity", "RY.Audit", "RY.DocumentImages"],
                "RY.Merchants" => ["RY.Identity", "RY.Audit", "RY.DocumentImages"],
                "RY.Organizations" => ["RY.Identity", "RY.Customers", "RY.Audit"],
                "RY.Ledger" => ["RY.Audit"],
                "RY.Products" => ["RY.Audit", "RY.Risk"],
                "RY.Risk" => ["RY.Audit"],
                "RY.Credit" => ["RY.Audit", "RY.Identity", "RY.Customers", "RY.Merchants", "RY.Organizations", "RY.Products", "RY.Risk"],
                "RY.Notifications" => ["RY.Customers", "RY.Merchants"],
                "RY.Payments" => ["RY.Audit", "RY.Credit", "RY.Ledger"],
                "RY.Orders" => ["RY.Audit", "RY.Merchants", "RY.Customers", "RY.Credit", "RY.Products", "RY.Payments", "RY.Ledger", "RY.Lending", "RY.Settlement", "RY.Treasury", "RY.Notifications"],
                "RY.Treasury" => ["RY.Audit", "RY.Payments", "RY.Ledger"],
                "RY.Reconciliation" => ["RY.Audit", "RY.Payments", "RY.Credit", "RY.Lending", "RY.Settlement", "RY.Treasury", "RY.Ledger"],
                "RY.Collections" => ["RY.Audit", "RY.Lending", "RY.Notifications"],
                "RY.Settlement" => ["RY.Audit", "RY.Merchants", "RY.Payments", "RY.Ledger", "RY.Notifications"],
                "RY.Lending" => ["RY.Audit", "RY.Customers", "RY.Credit", "RY.Products", "RY.Payments", "RY.Ledger", "RY.Notifications"],
                "RY.Crm" => ["RY.Audit", "RY.Customers", "RY.Lending", "RY.Identity"],
                _ => []
            };
            foreach (var dependency in module.GetReferencedAssemblies())
                if (dependency.Name!.StartsWith("RY.") && dependency.Name != Kernel.GetName().Name)
                    Assert.Contains(dependency.Name, allowed);
            using var image = Mono.Cecil.AssemblyDefinition.ReadAssembly(module.Location);
            foreach (var reference in image.MainModule.GetTypeReferences())
            {
                if (!Modules.Any(m => m.GetName().Name == reference.Scope.Name && m != module)) continue;
                Assert.StartsWith(reference.Scope.Name + ".Contracts.", reference.FullName);
            }
        }
    }

    [Fact]
    public void Credit_capacity_and_accounting_do_not_depend_on_each_other()
    {
        foreach (var name in new[] { "RY.Products", "RY.Risk", "RY.Credit" })
        {
            var module = Modules.Single(m => m.GetName().Name == name);
            Assert.DoesNotContain(module.GetReferencedAssemblies(), reference => reference.Name == "RY.Ledger");
        }
        var ledger = Modules.Single(m => m.GetName().Name == "RY.Ledger");
        Assert.DoesNotContain(ledger.GetReferencedAssemblies(), reference => reference.Name is "RY.Products" or "RY.Risk" or "RY.Credit");
    }

    [Fact]
    public void Kernel_is_independent_and_no_assembly_cycles_exist()
    {
        Assert.DoesNotContain(Kernel.GetReferencedAssemblies(), r => r.Name!.StartsWith("RY."));
        Forbid(Kernel, "RY.SharedKernel", "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql",
            "System.Security.Claims", "Microsoft.Extensions.Identity", "System.IdentityModel");
        Assert.DoesNotContain(Kernel.GetTypes(), t => System.Text.RegularExpressions.Regex.IsMatch(t.Name,
            "Auth|Password|Permission|Session|Identity|Otp|Role|Principal"));
        Assert.DoesNotContain(Images.GetReferencedAssemblies(), r => r.Name!.StartsWith("RY."));
        Forbid(Images, "RY.DocumentImages", "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql");
        var graph = Modules.Append(Host).Append(Kernel).Append(Images).ToDictionary(a => a.GetName().Name!);
        void Visit(string name, HashSet<string> path)
        {
            Assert.True(path.Add(name), $"Dependency cycle involving {name}");
            foreach (var edge in graph[name].GetReferencedAssemblies())
                if (graph.ContainsKey(edge.Name!)) Visit(edge.Name!, path);
            path.Remove(name);
        }
        foreach (var vertex in graph.Keys) Visit(vertex, []);
    }

    [Fact]
    public void Http_endpoints_must_not_use_database_apis()
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Npgsql", "System.Data.Common",
            .. Modules.Select(m => m.GetName().Name + ".Infrastructure")];
        Forbid(Host, "RY.Api.Endpoints", forbidden);
        foreach (var module in Modules.Where(m => ImplementedModules.Contains(m.GetName().Name) ||
            m.GetTypes().Any(t => t.Namespace?.StartsWith(m.GetName().Name + ".Presentation") == true)))
            Forbid(module, $"{module.GetName().Name}.Presentation", forbidden);
    }

    [Fact]
    public void Identity_does_not_own_customer_profiles_or_kyc_entities()
    {
        var identity = Modules.Single(m => m.GetName().Name == "RY.Identity");
        Assert.DoesNotContain(identity.GetTypes().Where(t => t.Namespace == "RY.Identity.Domain"),
            t => t.Name is "Customer" or "CustomerProfile" || t.Name.Contains("Kyc", StringComparison.OrdinalIgnoreCase)
                || t.GetProperties().Any(p => p.Name is "NationalId" or "BirthDate" or "CustomerNumber"));
    }

    [Fact]
    public void Templates_and_shared_ui_do_not_embed_business_workflows()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "backend/RY.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var scripts = Path.Combine(root.FullName, "scripts");
        var template = Directory.GetFiles(Path.Combine(scripts, "module-template"), "*", SearchOption.AllDirectories);
        Assert.NotEmpty(template);
        foreach (var file in template.Append(Path.Combine(scripts, "create-module.sh")))
            Assert.DoesNotMatch("(?i)identity|customers|password|otp|kyc", File.ReadAllText(file));

        var ui = Directory.GetFiles(Path.Combine(root.FullName, "frontend/packages/ui"), "*.ts*",
            SearchOption.AllDirectories).Where(p => !p.Contains("/node_modules/") && !p.Contains("/dist/"));
        Assert.NotEmpty(ui);
        foreach (var file in ui)
            Assert.DoesNotMatch(@"(?i)@ry/api-client|/api/v\d+/|customerProfile|kycApplication|verifyOtp|nationalCardFront|apps/customer",
                File.ReadAllText(file));
    }
}
