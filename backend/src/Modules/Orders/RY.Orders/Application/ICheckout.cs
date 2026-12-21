using RY.Orders.Contracts;

namespace RY.Orders.Application;

internal sealed record CheckoutCommand(string Token, string Action = "inspect", Guid? FacilityId = null,
    Guid? ProductVersionId = null, bool AcceptTerms = false, string? Simulation = null);

internal interface ICheckout
{
    Task<CheckoutView> Handle(Guid actor, CheckoutCommand input, CancellationToken ct);
}
