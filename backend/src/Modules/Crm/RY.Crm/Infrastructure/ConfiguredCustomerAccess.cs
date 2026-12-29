using Microsoft.Extensions.Configuration;
using RY.Crm.Application;

namespace RY.Crm.Infrastructure;

internal sealed class ConfiguredCustomerAccess(IConfiguration configuration) : ICustomerAccessScope
{
    public Guid[] OperatorsForCustomer(Guid customerId, int limit) => customerId == Guid.Empty ? [] :
        configuration.GetSection("Crm:CustomerAccess").GetChildren()
            .Select(section => Guid.TryParseExact(section.Key, "D", out var id) ? id : Guid.Empty)
            .Distinct().Where(id => id != Guid.Empty && ForOperator(id).Contains(customerId)).Take(limit).ToArray();

    public Guid[] ForOperator(Guid actorId)
    {
        if (actorId == Guid.Empty) return [];
        var binding = configuration.GetSection($"Crm:CustomerAccess:{actorId:D}");
        var values = binding.GetChildren().Take(101).ToArray();
        if (binding.Value is not null || values.Length > 100) return [];
        var customers = new HashSet<Guid>();
        foreach (var value in values)
        {
            if (value.Key.Length is < 1 or > 3 || !value.Key.All(char.IsAsciiDigit) ||
                value.Key.Length > 1 && value.Key[0] == '0' || value.GetChildren().Any() ||
                !Guid.TryParseExact(value.Value, "D", out var id) || id == Guid.Empty) return [];
            customers.Add(id);
        }
        return [.. customers];
    }
}
