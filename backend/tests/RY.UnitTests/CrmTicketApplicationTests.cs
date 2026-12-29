using RY.Crm.Application;
using RY.Crm.Domain;

namespace RY.UnitTests;

public sealed class CrmTicketApplicationTests
{
    [Fact]
    public async Task Supervisor_cannot_create_outside_customer_scope()
    {
        var actor = Actor(TicketPermissions.Read, TicketPermissions.Create, TicketPermissions.Supervise);
        var error = await Assert.ThrowsAsync<TicketError>(() => Commands().CreateAsync(actor, Guid.NewGuid(),
            new(Guid.NewGuid(), "Synthetic request", "other", "Synthetic body"), default));
        Assert.Equal(404, error.Status);
        Assert.Equal("crm.customer_not_found", error.Code);
    }

    [Theory]
    [InlineData("wait_customer", "crm.tickets.manage")]
    [InlineData("resolve", "crm.tickets.resolve")]
    [InlineData("cancel", "crm.tickets.manage")]
    [InlineData("return_to_open", "crm.tickets.manage")]
    public async Task Transitions_require_additional_reply_or_supervisor_grant(string action, string operation)
    {
        var error = await Assert.ThrowsAsync<TicketError>(() => Commands().TransitionAsync(Actor(TicketPermissions.Read, operation),
            Guid.NewGuid(), Guid.NewGuid(), new(action, "Operator reason", null, null, 1), default));
        Assert.Equal(403, error.Status);
    }

    [Fact]
    public async Task Mixed_classification_requires_both_priority_and_category_permissions()
    {
        var error = await Assert.ThrowsAsync<TicketError>(() => Commands().ClassifyAsync(Actor(TicketPermissions.Read, TicketPermissions.Priority),
            Guid.NewGuid(), Guid.NewGuid(), new("other", "High", 1), default));
        Assert.Equal(403, error.Status);
    }

    [Fact]
    public async Task Write_cannot_proceed_without_host_transaction()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Commands().MessageAsync(Actor(TicketPermissions.Read, TicketPermissions.Reply),
            Guid.NewGuid(), Guid.NewGuid(), new("Public response", 1), false, default));
    }

    [Fact]
    public void Search_normalizes_identifiers_and_dates_and_rejects_unbounded_or_ambiguous_filters()
    {
        var instant = new DateTimeOffset(2026, 12, 29, 17, 0, 0, TimeSpan.FromHours(3.5));
        var result = TicketQueryInput.Normalize(new(Reference: " tkt-۰۰۰۰۰۰۱۲ ", Status: "in_progress", CreatedFrom: instant));
        Assert.Equal(12L, result.Filter.Reference);
        Assert.Equal(TicketStatus.InProgress, result.Filter.Status);
        Assert.Equal(TimeSpan.Zero, result.Filter.CreatedFrom!.Value.Offset);
        Assert.Equal(20, result.Page.Size);
        Assert.Throws<TicketError>(() => TicketQueryInput.Normalize(new(PageSize: 51)));
        Assert.Throws<TicketError>(() => TicketQueryInput.Normalize(new(Assignment: "unassigned", Mine: true)));
        Assert.Throws<TicketError>(() => TicketQueryInput.Normalize(new(CreatedFrom: instant, CreatedTo: instant.AddDays(-1))));
    }

    // These checks exercise short-circuit gates; touching persistence or owner ports would fail the test.
    private static TicketCommands Commands() => new(null!, new EmptyScope(), null!, null!, null!, TimeProvider.System);
    private static TicketActor Actor(params string[] permissions) => new(Guid.NewGuid(), permissions.ToHashSet(StringComparer.Ordinal));

    private sealed class EmptyScope : ICustomerAccessScope
    {
        public Guid[] ForOperator(Guid actorId) => [];
        public Guid[] OperatorsForCustomer(Guid customerId, int limit) => throw new NotSupportedException();
    }
}
