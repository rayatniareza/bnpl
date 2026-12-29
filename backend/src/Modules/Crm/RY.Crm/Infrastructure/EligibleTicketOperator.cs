using RY.Crm.Application;
using RY.Identity.Contracts;

namespace RY.Crm.Infrastructure;

internal sealed class EligibleTicketOperator(ICustomerAccessScope scope, IStaffEligibility staff) : IEligibleTicketOperator
{
    public async Task<bool> CanReceiveAsync(Guid actor, Guid customerId, CancellationToken ct) =>
        scope.ForOperator(actor).Contains(customerId) && await staff.HasGrantAsync(actor, TicketPermissions.Read, ct);

    public Task<Guid[]> OptionsAsync(Guid customerId, CancellationToken ct) =>
        staff.FilterByGrantAsync(scope.OperatorsForCustomer(customerId, IStaffEligibility.MaximumCandidates), TicketPermissions.Read, ct);
}
