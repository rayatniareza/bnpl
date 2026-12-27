namespace RY.Collections.Application;

internal sealed record CaseUpdate(Guid? OfficerId, DateOnly? FollowUp, DateOnly? PromisedOn, string Note);
internal sealed record CaseView(Guid InstallmentId, Guid LoanId, Guid CustomerId, DateOnly DueDate, int DaysPastDue, string Bucket,
    string RemainingRial, bool Cleared, Guid? OfficerId, DateOnly? FollowUp, DateOnly? PromisedOn);
internal sealed record ContactView(Guid Id, Guid Actor, string Note, DateTimeOffset AtUtc);
internal interface ICollectionDesk
{
    Task<CaseView[]> List(int page, CancellationToken ct);
    Task<bool> Update(Guid installment, Guid actor, CaseUpdate update, CancellationToken ct);
    Task<ContactView[]> History(Guid installment, CancellationToken ct);
}
