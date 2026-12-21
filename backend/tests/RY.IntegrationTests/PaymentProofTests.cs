using RY.Payments.Contracts;

namespace RY.IntegrationTests;

public sealed partial class CreditTests
{
    private async Task<T> Committed<T>(Func<IPaymentOperations, Task<T>> action)
    {
        using var tx = OperationTransaction();
        var result = await InScope(action);
        tx.Complete();
        return result;
    }

    [Fact]
    public async Task Provider_receipt_is_durable_unique_and_consumed_only_on_commit()
    {
        var cmd = new PaymentRequest(PaymentPurpose.PurchaseInitialPayment, Guid.NewGuid(), Guid.NewGuid(), 30_000_000, "purchase");
        var intent = await Committed(p => p.InitiateAsync(cmd, default));
        var results = await Race(4, _ => Committed(p => p.SimulateAsync(intent.Id, Simulation.Success, default)));
        Assert.NotNull(Assert.Single(results.Select(r => r.EvidenceId).Distinct()));
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM payments.evidence"));
        Task<PaymentResult> Apply(IPaymentOperations p) => p.ConsumeAsync(intent.Id, cmd.Purpose, cmd.BusinessId, cmd.PartyId, cmd.AmountRial, default);
        await Assert.ThrowsAsync<PaymentException>(() => Committed(p => p.ConsumeAsync(intent.Id, cmd.Purpose, cmd.BusinessId, cmd.PartyId, 1, default)));
        await Assert.ThrowsAsync<PaymentException>(() => Committed(p => p.ConsumeAsync(intent.Id, cmd.Purpose, cmd.BusinessId, Guid.NewGuid(), cmd.AmountRial, default)));
        using (OperationTransaction()) await InScope<IPaymentOperations, PaymentResult>(Apply);
        Assert.Equal(0L, await Scalar<long>("SELECT count(*) FROM payments.consumption"));
        await Committed(Apply);
        await Assert.ThrowsAsync<PaymentException>(() => Committed(Apply));
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM payments.consumption"));
    }

    [Fact]
    public async Task Delayed_simulation_requires_provider_inquiry_without_new_charge()
    {
        var cmd = new PaymentRequest(PaymentPurpose.PartialRepayment, Guid.NewGuid(), Guid.NewGuid(), 12, "partial");
        var intent = await Committed(p => p.InitiateAsync(cmd, default));
        var waiting = await Committed(p => p.SimulateAsync(intent.Id, Simulation.DelayedSuccess, default));
        Assert.Null(waiting.EvidenceId);
        Assert.Equal(PaymentStatus.PendingResolution, waiting.Status);
        await Assert.ThrowsAsync<PaymentException>(() => Committed(p => p.SimulateAsync(intent.Id, Simulation.Success, default)));
        clock.Advance(TimeSpan.FromSeconds(6));
        var received = await Committed(p => p.InquireAsync(intent.Id, default));
        Assert.NotNull(received.EvidenceId);
        Assert.Equal(received, await Committed(p => p.InquireAsync(intent.Id, default)));
        Assert.Equal(1L, await Scalar<long>("SELECT count(*) FROM payments.provider_attempts"));
    }
}
