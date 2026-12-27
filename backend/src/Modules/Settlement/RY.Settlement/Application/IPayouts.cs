namespace RY.Settlement.Application;

internal sealed record PayoutInput(Guid MerchantId, string Simulation = "success");
internal sealed record PayoutView(Guid Id, Guid MerchantId, string AmountRial, string Status, Guid MakerId,
    Guid? ApproverId, Guid? JournalId, Guid[] Orders, DateTimeOffset CreatedAtUtc, string Currency = "IRR");
internal sealed record PayoutDetail(PayoutView Batch, Guid? PaymentId, string? ProviderStatus, bool HasVerifiedEvidence);
internal interface IPayouts
{
    Task<PayoutView> Prepare(Guid actor, PayoutInput input, string key, CancellationToken ct);
    Task<PayoutView> Approve(Guid actor, Guid id, CancellationToken ct);
    Task<PayoutView[]> List(CancellationToken ct);
    Task<PayoutDetail?> Detail(Guid id, CancellationToken ct);
}
