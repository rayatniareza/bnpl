using RY.Crm.Application;
using RY.Identity.Contracts;

namespace RY.Crm.Infrastructure;

internal sealed class EligibleTicketOperator(ICustomerAccessScope scope, IStaffEligibility staff) : IEligibleTicketOperator
{
    public async Task<bool> CanReceiveAsync(Guid actor, Guid customerId, CancellationToken ct) =>
        scope.ForOperator(actor).Contains(customerId) && await staff.HasGrantAsync(actor, "crm.tickets.read", ct);
}
