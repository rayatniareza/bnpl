using RY.Crm.Domain;

namespace RY.UnitTests;

public class CrmTicketLifecycleTests
{
    [Fact]
    public void Customer_intake_and_public_activity_follow_the_conversation_projection()
    {
        var ticket = Ticket.Create(Guid.NewGuid(), new("other", "Other"), "Support", "First", Actor, Now, source: TicketSource.CustomerApp);
        Assert.Equal(TicketSource.CustomerApp, ticket.Source);
        Assert.Equal(TicketAuthorKind.Customer, Assert.Single(ticket.Messages).AuthorKind);
        Assert.Equal("received", RY.Crm.Application.CustomerConversations.Project(ticket).Status);
        ticket.Transition(Actor, TicketTransition.Triage, Now.AddMinutes(1));
        ticket.AddInternalNote(Actor, "Private", Now.AddMinutes(2));
        Assert.Equal(Now, ticket.LastPublicActivityAt);
        ticket.Claim(Actor, Now.AddMinutes(3));
        ticket.Transition(Actor, TicketTransition.Start, Now.AddMinutes(4));
        ticket.Transition(Actor, TicketTransition.WaitInternal, Now.AddMinutes(5), reason: "Internal handoff");
        Assert.Equal(Now.AddMinutes(4), ticket.LastPublicActivityAt);
        ticket.Transition(Actor, TicketTransition.Resume, Now.AddMinutes(6), reason: "Internal handoff complete");
        ticket.Transition(Actor, TicketTransition.WaitCustomer, Now.AddMinutes(7), body: "Please clarify");
        ticket.Reply(Guid.NewGuid(), "Clarification", Now.AddMinutes(8), isCustomer: true);
        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Equal(Now.AddMinutes(8), ticket.LastPublicActivityAt);
        ticket.Transition(Actor, TicketTransition.Resolve, Now.AddMinutes(9), body: "Outcome", resolutionCode: "completed");
        Assert.False(RY.Crm.Application.CustomerConversations.Project(ticket).CanReply);
        Assert.Throws<TicketRuleException>(() => ticket.Reply(Guid.NewGuid(), "Late", Now, isCustomer: true));
    }

    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static Ticket New() => Ticket.Create(Guid.NewGuid(), new("account", "Account"), "Subject", "Initial message", Actor, Now);

    [Fact]
    public void Starts_unassigned_with_a_public_operator_message()
    {
        var ticket = New();
        Assert.Equal(TicketStatus.New, ticket.Status);
        Assert.Equal(TicketPriority.Normal, ticket.Priority);
        Assert.Equal(TicketSource.Backoffice, ticket.Source);
        Assert.Null(ticket.AssigneeId);
        var message = Assert.Single(ticket.Messages);
        Assert.Equal(TicketMessageAudience.Public, message.Audience);
        Assert.Equal(TicketAuthorKind.Operator, message.AuthorKind);
        Assert.Equal(Actor, message.ActorId);
        Assert.Equal("TKT-00000042", Ticket.FormatReference(42));
        Assert.True(Ticket.TryParseReference("TKT-00000042", out var number));
        Assert.Equal(42L, number);
    }

    [Fact]
    public void Resolves_with_a_public_outcome_and_closes_explicitly()
    {
        var ticket = New();
        ticket.Transition(Actor, TicketTransition.Triage, Now);
        Assert.Throws<TicketRuleException>(() => ticket.Transition(Actor, TicketTransition.Start, Now));
        ticket.Claim(Actor, Now);
        Assert.Throws<TicketRuleException>(() => ticket.Claim(Guid.NewGuid(), Now));
        ticket.Transition(Actor, TicketTransition.Start, Now);
        Assert.Throws<TicketRuleException>(() => ticket.Assign(Actor, null, "Unassign", Now));
        Assert.Throws<TicketRuleException>(() => ticket.Transition(Actor, TicketTransition.Resolve, Now));
        ticket.Transition(Actor, TicketTransition.WaitCustomer, Now, body: "Please clarify.");
        ticket.Transition(Actor, TicketTransition.Resume, Now, reason: "Issue clarified");
        ticket.Transition(Actor, TicketTransition.WaitInternal, Now, reason: "Internal handoff");
        ticket.Transition(Actor, TicketTransition.Resume, Now, reason: "Handoff complete");
        ticket.Transition(Actor, TicketTransition.Resolve, Now.AddMinutes(1), body: "Resolved outcome", resolutionCode: "completed");
        Assert.Equal(TicketStatus.Resolved, ticket.Status);
        Assert.Equal(Now.AddMinutes(1), ticket.ResolvedAt);
        Assert.Null(ticket.ClosedAt);
        ticket.Transition(Actor, TicketTransition.Close, Now.AddMinutes(2), reason: "Confirmed");
        Assert.Equal(TicketStatus.Closed, ticket.Status);
        Assert.Equal(Now.AddMinutes(2), ticket.ClosedAt);
        Assert.Throws<TicketRuleException>(() => ticket.Reply(Actor, "Late reply", Now));
        Assert.Throws<TicketRuleException>(() => ticket.AddInternalNote(Actor, "Late note", Now));
        Assert.Equal(ticket.Version, ticket.History.Count);
    }

    [Fact]
    public void Notes_do_not_change_public_activity_and_invalid_classification_does_not_change_version()
    {
        var ticket = New();
        ticket.AddInternalNote(Actor, "Private text", Now.AddMinutes(1));
        Assert.Equal(Now, ticket.LastPublicActivityAt);
        Assert.Equal(TicketMessageAudience.Internal, ticket.Messages[^1].Audience);
        var version = ticket.Version;
        Assert.Throws<TicketRuleException>(() => ticket.Classify(Actor, null, (TicketPriority)99, Now));
        var category = new TicketCategory("disabled", "Disabled");
        category.Update("Disabled", false, 1);
        Assert.Throws<TicketRuleException>(() => ticket.Classify(Actor, category, null, Now));
        Assert.Equal(version, ticket.Version);
    }
}
