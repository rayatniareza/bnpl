namespace RY.Crm.Domain;

internal enum TicketHistoryKind { Created, Status, Assignment, Classification, PublicMessage, InternalNote }

internal sealed class TicketHistory
{
    private TicketHistory() { }

    internal TicketHistory(Guid ticketId, int version, TicketHistoryKind kind, Guid actorId, DateTimeOffset createdAt,
        string? reason = null, TicketStatus? fromStatus = null, TicketStatus? toStatus = null,
        Guid? fromAssigneeId = null, Guid? toAssigneeId = null, string? fromCategoryCode = null,
        string? toCategoryCode = null, TicketPriority? fromPriority = null, TicketPriority? toPriority = null)
    {
        TicketId = ticketId;
        Version = version;
        Kind = kind;
        ActorId = actorId;
        CreatedAt = createdAt;
        Reason = reason;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        FromAssigneeId = fromAssigneeId;
        ToAssigneeId = toAssigneeId;
        FromCategoryCode = fromCategoryCode;
        ToCategoryCode = toCategoryCode;
        FromPriority = fromPriority;
        ToPriority = toPriority;
    }

    public Guid TicketId { get; private set; }
    public int Version { get; private set; }
    public TicketHistoryKind Kind { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? Reason { get; private set; }
    public TicketStatus? FromStatus { get; private set; }
    public TicketStatus? ToStatus { get; private set; }
    public Guid? FromAssigneeId { get; private set; }
    public Guid? ToAssigneeId { get; private set; }
    public string? FromCategoryCode { get; private set; }
    public string? ToCategoryCode { get; private set; }
    public TicketPriority? FromPriority { get; private set; }
    public TicketPriority? ToPriority { get; private set; }
}
