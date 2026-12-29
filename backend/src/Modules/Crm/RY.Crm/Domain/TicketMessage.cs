namespace RY.Crm.Domain;

internal enum TicketMessageAudience { Public, Internal }
internal enum TicketAuthorKind { Operator, Customer }

internal sealed class TicketMessage
{
    private TicketMessage() { }

    internal TicketMessage(Guid ticketId, int version, TicketMessageAudience audience, TicketAuthorKind authorKind, Guid actorId, DateTimeOffset createdAt, string body)
    {
        Id = Guid.NewGuid();
        TicketId = ticketId;
        Version = version;
        Audience = audience;
        AuthorKind = authorKind;
        ActorId = actorId;
        CreatedAt = createdAt;
        Body = body;
    }

    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public int Version { get; private set; }
    public TicketMessageAudience Audience { get; private set; }
    public TicketAuthorKind AuthorKind { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string Body { get; private set; } = null!;
}
