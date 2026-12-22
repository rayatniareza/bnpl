namespace RY.Orders.Application;

internal sealed record ClientRegistration(Guid TerminalId, string[] Scopes);
internal sealed record ClientView(Guid Id, Guid TerminalId, string[] Scopes, bool Subscribed, bool Revoked, string? Credential = null);
internal sealed record Capability(Guid ClientId, Guid MerchantId, Guid TerminalId, Guid OwnerId, string[] Scopes);
internal sealed record WebhookDestination(string Receiver);
internal sealed record DeliveryView(Guid Id, Guid OrderId, string Event, int Attempts, DateTimeOffset? DeliveredAt);
internal interface IIntegrationDesk
{
    Task<ClientView> Issue(Guid owner, Guid merchant, ClientRegistration input, CancellationToken ct);
    Task<ClientView> Change(Guid owner, Guid merchant, Guid client, bool revoke, CancellationToken ct);
    Task<ClientView[]> List(Guid owner, Guid merchant, CancellationToken ct);
    Task<Capability?> Authenticate(string credential, CancellationToken ct);
    Task Subscribe(Guid id, string receiver, CancellationToken ct);
    Task<DeliveryView[]> History(Guid id, CancellationToken ct);
}
