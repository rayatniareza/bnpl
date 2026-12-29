namespace RY.Crm.Domain;

internal sealed class TicketOperationReceipt
{
    public const int CommandMax = 80;
    public const int PayloadFingerprintMax = 128;

    private TicketOperationReceipt() { }

    public TicketOperationReceipt(Guid actorId, Guid operationKey, string command, string payloadFingerprint,
        Guid? ticketId, int resultVersion, DateTimeOffset createdAt, string? categoryCode = null, Guid? categoryId = null)
    {
        var isTicketResult = ticketId is not null && categoryCode is null && categoryId is null;
        var isCategoryResult = ticketId is null && categoryCode is not null && categoryId is not null;
        if ((!isTicketResult && !isCategoryResult) || actorId == Guid.Empty || operationKey == Guid.Empty ||
            ticketId == Guid.Empty || categoryId == Guid.Empty || resultVersion < 1 ||
            string.IsNullOrWhiteSpace(command) || command.Length > CommandMax ||
            string.IsNullOrWhiteSpace(payloadFingerprint) || payloadFingerprint.Length > PayloadFingerprintMax)
            throw new TicketRuleException("invalid_operation_receipt");

        ActorId = actorId;
        OperationKey = operationKey;
        Command = command;
        PayloadFingerprint = payloadFingerprint;
        TicketId = ticketId;
        CategoryCode = categoryCode;
        CategoryId = categoryId;
        ResultVersion = resultVersion;
        CreatedAt = createdAt.ToUniversalTime();
    }

    public Guid ActorId { get; private set; }
    public Guid OperationKey { get; private set; }
    public string Command { get; private set; } = null!;
    public string PayloadFingerprint { get; private set; } = null!;
    public Guid? TicketId { get; private set; }
    public string? CategoryCode { get; private set; }
    public Guid? CategoryId { get; private set; }
    public int ResultVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
