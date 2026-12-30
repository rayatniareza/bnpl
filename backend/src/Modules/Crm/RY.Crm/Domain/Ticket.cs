using System.Globalization;

namespace RY.Crm.Domain;

internal enum TicketStatus { New, Open, InProgress, WaitingForCustomer, WaitingForInternal, Resolved, Closed, Cancelled }
internal enum ConversationState { Received, InReview, AwaitingYou, Answered, Ended }
internal enum TicketPriority { Low, Normal, High, Urgent }
internal enum TicketSource { Backoffice, CustomerApp }
internal enum TicketTransition { Triage, Start, WaitCustomer, WaitInternal, Resume, Resolve, Close, Cancel, ReturnToOpen }

internal sealed class Ticket
{
    private const string ReferencePrefix = "TKT-";
    private readonly List<TicketMessage> _messages = [];
    private readonly List<TicketHistory> _history = [];

    private Ticket() { }

    public Guid Id { get; private set; }
    public long ReferenceNumber { get; private set; }
    public string Reference => FormatReference(ReferenceNumber);
    public Guid CustomerId { get; private set; }
    public string CategoryCode { get; private set; } = null!;
    public string Subject { get; private set; } = null!;
    public TicketStatus Status { get; private set; }
    internal ConversationState PublicState => ForCustomer(Status);
    public TicketPriority Priority { get; private set; }
    public TicketSource Source { get; private set; }
    public Guid? AssigneeId { get; private set; }
    public string? ResolutionCode { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset LastPublicActivityAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<TicketMessage> Messages => _messages.AsReadOnly();
    public IReadOnlyList<TicketHistory> History => _history.AsReadOnly();

    public static string FormatReference(long number) => ReferencePrefix + number.ToString("D8", CultureInfo.InvariantCulture);

    public static bool TryParseReference(string? reference, out long number)
    {
        number = 0;
        return reference is not null && reference.StartsWith(ReferencePrefix, StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(reference.AsSpan(ReferencePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
            number > 0 && string.Equals(reference, FormatReference(number), StringComparison.OrdinalIgnoreCase);
    }

    public static Ticket Create(Guid customerId, TicketCategory category, string? subject, string? body, Guid actorId,
        DateTimeOffset now, string? reason = null, TicketPriority priority = TicketPriority.Normal, TicketSource source = TicketSource.Backoffice)
    {
        if (customerId == Guid.Empty)
            throw new TicketRuleException("invalid_customer");
        RequireActiveCategory(category);
        var normalizedBody = TicketText.Body(body);
        var normalizedReason = reason is null ? null : TicketText.Reason(reason);
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(), CustomerId = customerId, CategoryCode = category.Code,
            Subject = TicketText.Subject(subject), Status = TicketStatus.New, Priority = priority, Source = source,
            CreatedAt = now.ToUniversalTime()
        };
        ticket.BeginMutation(actorId, now);
        ticket.RecordMessage(actorId, normalizedBody, TicketMessageAudience.Public,
            source == TicketSource.CustomerApp ? TicketAuthorKind.Customer : TicketAuthorKind.Operator);
        ticket._history.Add(new(ticket.Id, ticket.Version, TicketHistoryKind.Created, actorId, ticket.UpdatedAt,
            reason: normalizedReason, toStatus: ticket.Status, toCategoryCode: ticket.CategoryCode, toPriority: ticket.Priority));
        return ticket;
    }

    public void Reply(Guid actorId, string? body, DateTimeOffset now, bool isCustomer = false)
    {
        RequireActive();
        var normalized = TicketText.Body(body);
        BeginMutation(actorId, now);
        RecordMessage(actorId, normalized, TicketMessageAudience.Public, isCustomer ? TicketAuthorKind.Customer : TicketAuthorKind.Operator);
        if (isCustomer && Status == TicketStatus.WaitingForCustomer)
            ChangeStatus(actorId, TicketStatus.InProgress);
        else
            _history.Add(new(Id, Version, TicketHistoryKind.PublicMessage, actorId, UpdatedAt));
    }

    public void AddInternalNote(Guid actorId, string? body, DateTimeOffset now)
    {
        RequireNotTerminal();
        var normalized = TicketText.Body(body);
        BeginMutation(actorId, now);
        RecordMessage(actorId, normalized, TicketMessageAudience.Internal);
        _history.Add(new(Id, Version, TicketHistoryKind.InternalNote, actorId, UpdatedAt));
    }

    public void Claim(Guid actorId, DateTimeOffset now)
    {
        RequireActive();
        if (AssigneeId is not null)
            throw new TicketRuleException("already_assigned", isConflict: true);
        ChangeAssignment(actorId, actorId, now);
    }

    public void Assign(Guid actorId, Guid? assigneeId, string? reason, DateTimeOffset now)
    {
        RequireActive();
        if (assigneeId == Guid.Empty)
            throw new TicketRuleException("invalid_assignee");
        if (assigneeId is null && IsActiveWork)
            throw new TicketRuleException("assignee_required", isConflict: true);
        if (assigneeId == AssigneeId)
            throw new TicketRuleException("assignment_unchanged", isConflict: true);
        ChangeAssignment(actorId, assigneeId, now, TicketText.Reason(reason));
    }

    public void Classify(Guid actorId, TicketCategory? category, TicketPriority? priority, DateTimeOffset now)
    {
        RequireActive();
        if (category is null && priority is null)
            throw new TicketRuleException("classification_required");
        if (category is not null)
            RequireActiveCategory(category);
        if (priority is not null && !Enum.IsDefined(priority.Value))
            throw new TicketRuleException("invalid_priority");

        BeginMutation(actorId, now);
        var fromCategoryCode = CategoryCode;
        var fromPriority = Priority;
        CategoryCode = category?.Code ?? CategoryCode;
        Priority = priority ?? Priority;
        _history.Add(new(Id, Version, TicketHistoryKind.Classification, actorId, UpdatedAt,
            fromCategoryCode: fromCategoryCode, toCategoryCode: CategoryCode, fromPriority: fromPriority, toPriority: Priority));
    }

    public void Transition(Guid actorId, TicketTransition action, DateTimeOffset now, string? reason = null,
        string? body = null, string? resolutionCode = null, bool isCustomer = false)
    {
        var target = action switch
        {
            TicketTransition.Triage when !isCustomer && Status == TicketStatus.New => TicketStatus.Open,
            TicketTransition.Start when !isCustomer && Status == TicketStatus.Open => TicketStatus.InProgress,
            TicketTransition.WaitCustomer when !isCustomer && Status == TicketStatus.InProgress => TicketStatus.WaitingForCustomer,
            TicketTransition.WaitInternal when !isCustomer && Status == TicketStatus.InProgress => TicketStatus.WaitingForInternal,
            TicketTransition.Resume when !isCustomer && Status is TicketStatus.WaitingForCustomer or TicketStatus.WaitingForInternal => TicketStatus.InProgress,
            TicketTransition.Resolve when !isCustomer && Status == TicketStatus.InProgress => TicketStatus.Resolved,
            TicketTransition.Close when Status == TicketStatus.Resolved => TicketStatus.Closed,
            TicketTransition.Cancel when IsActive && (!isCustomer || Status is TicketStatus.New or TicketStatus.Open) => TicketStatus.Cancelled,
            TicketTransition.ReturnToOpen when !isCustomer && IsActiveWork => TicketStatus.Open,
            _ => throw new TicketRuleException("invalid_transition", isConflict: true)
        };

        if (target == TicketStatus.InProgress && AssigneeId is null)
            throw new TicketRuleException("assignee_required", isConflict: true);

        var writesPublicMessage = action is TicketTransition.WaitCustomer or TicketTransition.Resolve;
        var requiresReason = action is TicketTransition.WaitInternal or TicketTransition.Resume or
            TicketTransition.Cancel or TicketTransition.ReturnToOpen || (action == TicketTransition.Close && !isCustomer);
        if (!writesPublicMessage && body is not null || action != TicketTransition.Resolve && resolutionCode is not null)
            throw new TicketRuleException("unexpected_transition_input");

        var normalizedReason = requiresReason || reason is not null ? TicketText.Reason(reason) : null;
        var normalizedBody = writesPublicMessage ? TicketText.Body(body) : null;
        var normalizedResolutionCode = action == TicketTransition.Resolve ? TicketText.ResolutionCode(resolutionCode) : null;

        BeginMutation(actorId, now);
        if (normalizedBody is not null)
            RecordMessage(actorId, normalizedBody, TicketMessageAudience.Public);
        if (normalizedResolutionCode is not null)
            ResolutionCode = normalizedResolutionCode;
        ChangeStatus(actorId, target, normalizedReason);
    }

    private bool IsActiveWork => Status is TicketStatus.InProgress or TicketStatus.WaitingForCustomer or TicketStatus.WaitingForInternal;
    internal bool IsActive => Status is TicketStatus.New or TicketStatus.Open || IsActiveWork;

    private void RequireActive()
    {
        if (!IsActive)
            throw new TicketRuleException("ticket_not_active", isConflict: true);
    }

    private void RequireNotTerminal()
    {
        if (Status is TicketStatus.Closed or TicketStatus.Cancelled)
            throw new TicketRuleException("ticket_terminal", isConflict: true);
    }

    private static void RequireActiveCategory(TicketCategory category)
    {
        if (!category.IsActive)
            throw new TicketRuleException("category_inactive");
    }

    private void BeginMutation(Guid actorId, DateTimeOffset now)
    {
        if (actorId == Guid.Empty)
            throw new TicketRuleException("invalid_actor");
        Version = checked(Version + 1);
        UpdatedAt = now.ToUniversalTime();
    }

    private void RecordMessage(Guid actorId, string body, TicketMessageAudience audience, TicketAuthorKind authorKind = TicketAuthorKind.Operator)
    {
        _messages.Add(new(Id, Version, audience, authorKind, actorId, UpdatedAt, body));
        if (audience == TicketMessageAudience.Public)
            LastPublicActivityAt = UpdatedAt;
    }

    private void ChangeAssignment(Guid actorId, Guid? assigneeId, DateTimeOffset now, string? reason = null)
    {
        BeginMutation(actorId, now);
        var from = AssigneeId;
        AssigneeId = assigneeId;
        _history.Add(new(Id, Version, TicketHistoryKind.Assignment, actorId, UpdatedAt,
            reason: reason, fromAssigneeId: from, toAssigneeId: AssigneeId));
    }

    private void ChangeStatus(Guid actorId, TicketStatus target, string? reason = null)
    {
        var from = Status;
        Status = target;
        if (ForCustomer(from) != ForCustomer(target)) LastPublicActivityAt = UpdatedAt;
        if (target == TicketStatus.Resolved) ResolvedAt = UpdatedAt;
        if (target == TicketStatus.Closed) ClosedAt = UpdatedAt;
        _history.Add(new(Id, Version, TicketHistoryKind.Status, actorId, UpdatedAt,
            reason: reason, fromStatus: from, toStatus: target));
    }

    private static ConversationState ForCustomer(TicketStatus status) => status switch
    {
        TicketStatus.New or TicketStatus.Open => ConversationState.Received,
        TicketStatus.InProgress or TicketStatus.WaitingForInternal => ConversationState.InReview,
        TicketStatus.WaitingForCustomer => ConversationState.AwaitingYou,
        TicketStatus.Resolved => ConversationState.Answered,
        TicketStatus.Closed or TicketStatus.Cancelled => ConversationState.Ended,
        _ => throw new InvalidOperationException("CRM ticket has no public status mapping.")
    };
}
