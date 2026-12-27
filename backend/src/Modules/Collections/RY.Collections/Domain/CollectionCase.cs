namespace RY.Collections.Domain;

internal sealed class CollectionCase
{
    public Guid InstallmentId { get; init; }
    public Guid CustomerId { get; init; }
    public Guid LoanId { get; init; }
    public DateOnly DueDate { get; init; }
    public DateTimeOffset OpenedAtUtc { get; init; }
    public DateTimeOffset? ClearedAtUtc { get; set; }
    public Guid? OfficerId { get; set; }
    public DateOnly? FollowUp { get; set; }
    public DateOnly? PromisedOn { get; set; }
}

internal sealed record Contact(Guid Id, Guid InstallmentId, Guid Actor, string Note, DateTimeOffset AtUtc);
