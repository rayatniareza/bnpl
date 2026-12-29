using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RY.Audit.Contracts;
using RY.Crm.Application;
using RY.Crm.Domain;
using RY.Crm.Infrastructure;
using RY.Customers.Contracts;
using RY.Identity.Contracts;
using RY.Identity.Infrastructure;

namespace RY.UnitTests;

public sealed class CrmWorkspaceTests
{
    private const string OfflineConnection = "Host=127.0.0.1;Port=1;Database=sql_only;Username=sql_only";

    [Fact]
    public void Dashboard_and_eligibility_queries_translate_to_scoped_postgres_queries_without_a_connection()
    {
        using var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(OfflineConnection).Options);
        var counts = new EfTicketStore(crm).StatusCounts(new([Guid.NewGuid()], Guid.NewGuid(), false)).ToQueryString();
        Assert.Contains("GROUP BY", counts);
        Assert.Contains("count(*)", counts);
        Assert.Contains("customer_id", counts);
        Assert.Contains("assignee_id IS NULL", counts);

        using var identity = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql(OfflineConnection).Options);
        var staff = new Sessions(identity, TimeProvider.System, null!, null!);
        var options = staff.StaffWithGrant([Guid.NewGuid()], TicketPermissions.Read).OrderBy(id => id).ToQueryString();
        Assert.Contains("SELECT DISTINCT", options);
        Assert.Contains("user_roles", options);
        Assert.Contains("must_change_password", options);
        Assert.Contains("suspended", options);
        Assert.Contains("permissions", options);
        Assert.DoesNotContain("display_name", options);
        Assert.DoesNotContain("user_name", options);
    }

    [Fact]
    public async Task Dashboard_requires_read_and_projects_scoped_totals_with_a_bounded_recent_page()
    {
        var fixture = new Fixture();
        await Denied(() => fixture.Queries.DashboardAsync(fixture.Actor(), default), 403);
        var row = fixture.Ticket();
        fixture.Rows = [row];
        fixture.Counts = [new(TicketStatus.New, 42, 17, 25), new(TicketStatus.Closed, 3, 3, 0)];
        var result = await fixture.Queries.DashboardAsync(fixture.Actor(TicketPermissions.Read), default);
        Assert.Equal(Enum.GetValues<TicketStatus>().Length, result.Counts.Count);
        Assert.Equal(42, result.Counts["New"]);
        Assert.Equal(3, result.Counts["Closed"]);
        Assert.Equal(0, result.Counts["Resolved"]);
        Assert.Equal(20, result.Mine);
        Assert.Equal(25, result.Unassigned);
        Assert.Equal(row.Id, Assert.Single(result.Recent).Id);
        Assert.Equal(10, fixture.PageSize);
        Assert.Equal([fixture.CustomerId], fixture.Visibility!.Customers);
        Assert.Equal(fixture.ActorId, fixture.Visibility.Actor);
        Assert.False(fixture.Visibility.Supervised);

        fixture.Scoped = false;
        fixture.Visibility = null;
        result = await fixture.Queries.DashboardAsync(fixture.Actor(TicketPermissions.Read, TicketPermissions.Supervise), default);
        Assert.Empty(result.Recent);
        Assert.All(result.Counts.Values, count => Assert.Equal(0, count));
        Assert.Null(fixture.Visibility);
    }

    [Fact]
    public async Task Lookup_enforces_both_ticket_grants_and_returns_only_the_verified_exact_safe_projection()
    {
        var fixture = new Fixture();
        var input = new TicketCustomerLookupRequest(fixture.CustomerId.ToString("D"));
        var actor = fixture.Actor(TicketPermissions.Read, TicketPermissions.Create);
        await Denied(() => fixture.Queries.CustomerLookupAsync(fixture.Actor(TicketPermissions.Read), input, default), 403);
        await Denied(() => fixture.Queries.CustomerLookupAsync(fixture.Actor(TicketPermissions.Create), input, default), 403);
        await Denied(() => fixture.Queries.CustomerLookupAsync(actor, new(" " + input.CustomerId), default), 400);
        var scoped = await Denied(() => fixture.Queries.CustomerLookupAsync(actor, new(Guid.NewGuid().ToString("D")), default), 404);
        Assert.Equal(0, fixture.LookupCalls);

        var unverifiedOrMissing = await Denied(() => fixture.Queries.CustomerLookupAsync(actor, input, default), 404);
        Assert.Equal(scoped.Code, unverifiedOrMissing.Code);
        fixture.Customer = new(fixture.CustomerId, "RY-C-1", "+9891*****001");
        var result = await fixture.Queries.CustomerLookupAsync(actor, input, default);
        var json = JsonSerializer.SerializeToElement(result, JsonSerializerOptions.Web);
        Assert.Equal(new[] { "customerNumber", "id", "maskedMobile" }, json.EnumerateObject().Select(x => x.Name).Order());
        Assert.Equal(fixture.Customer, result);
        Assert.Equal("TicketCustomerLookup", Assert.Single(fixture.Audits));
    }

    [Fact]
    public async Task Options_require_assignment_and_ticket_custody_before_resolving_eligible_destination_ids()
    {
        var fixture = new Fixture();
        var ticket = fixture.Ticket();
        var other = Guid.NewGuid();
        ticket.Assign(fixture.ActorId, other, "Synthetic assignment", DateTimeOffset.UnixEpoch);
        fixture.Rows = [ticket];
        fixture.Eligible = [other];
        await Denied(() => fixture.Queries.AssigneeOptionsAsync(fixture.Actor(TicketPermissions.Read), ticket.Id, default), 403);
        await Denied(() => fixture.Queries.AssigneeOptionsAsync(fixture.Actor(TicketPermissions.Assign), ticket.Id, default), 403);
        await Denied(() => fixture.Queries.AssigneeOptionsAsync(fixture.Actor(TicketPermissions.Read, TicketPermissions.Assign), ticket.Id, default), 404);
        Assert.Null(fixture.OptionSubject);

        var actor = fixture.Actor(TicketPermissions.Read, TicketPermissions.Assign, TicketPermissions.Supervise);
        var result = await fixture.Queries.AssigneeOptionsAsync(actor, ticket.Id, default);
        Assert.Equal(new TicketAssigneeOption(other, other.ToString("D")), Assert.Single(result));
        Assert.Equal(fixture.CustomerId, fixture.OptionSubject);
        fixture.Scoped = false;
        await Denied(() => fixture.Queries.AssigneeOptionsAsync(actor, ticket.Id, default), 404);
    }

    [Fact]
    public async Task Destination_directory_uses_only_valid_matching_scopes_in_one_bounded_identity_request()
    {
        var customer = Guid.NewGuid();
        var valid = Guid.NewGuid();
        var invalid = Guid.NewGuid();
        var unscoped = Guid.NewGuid();
        var settings = new Dictionary<string, string?>
        {
            [$"Crm:CustomerAccess:{valid:D}:0"] = customer.ToString("D"),
            [$"Crm:CustomerAccess:{invalid:D}:0"] = customer.ToString("D"),
            [$"Crm:CustomerAccess:{invalid:D}:00"] = customer.ToString("D"),
            [$"Crm:CustomerAccess:{unscoped:D}:0"] = Guid.NewGuid().ToString("D")
        };
        var scope = new ConfiguredCustomerAccess(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        var staff = new StaffFixture(valid);
        var eligible = new EligibleTicketOperator(scope, staff);
        Assert.Equal([valid], await eligible.OptionsAsync(customer, default));
        Assert.Equal([valid], staff.Candidates);
        Assert.Equal(TicketPermissions.Read, staff.Permission);

        for (var index = 0; index < 110; index++) settings[$"Crm:CustomerAccess:{Guid.NewGuid():D}:0"] = customer.ToString("D");
        scope = new ConfiguredCustomerAccess(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        await new EligibleTicketOperator(scope, staff).OptionsAsync(customer, default);
        Assert.Equal(IStaffEligibility.MaximumCandidates, staff.Candidates.Length);
    }

    [Fact]
    public async Task Classification_history_is_opt_in_and_does_not_expose_notes_or_private_reason()
    {
        var fixture = new Fixture();
        var ticket = fixture.Ticket();
        fixture.Rows = [ticket];
        ticket.AddInternalNote(fixture.ActorId, "Synthetic internal note", DateTimeOffset.UnixEpoch);
        ticket.Classify(fixture.ActorId, new("technical", "Technical"), TicketPriority.Urgent, DateTimeOffset.UnixEpoch);
        await Denied(() => fixture.Queries.HistoryAsync(fixture.Actor(TicketPermissions.Read), ticket.Id, "classification", null, null, default), 403);
        var actor = fixture.Actor(TicketPermissions.Read, TicketPermissions.History);
        var row = Assert.Single((await fixture.Queries.HistoryAsync(actor, ticket.Id, "classification", null, null, default)).Items);
        Assert.Equal(TicketHistoryKind.Classification, fixture.HistoryFilter);
        Assert.Equal(("classification", "other", "technical", "Normal", "Urgent"),
            (row.Kind, row.FromCategoryCode, row.ToCategoryCode, row.FromPriority, row.ToPriority));
        Assert.Null(row.Reason);
        var defaultRow = Assert.Single((await fixture.Queries.HistoryAsync(actor, ticket.Id, null, null, null, default)).Items);
        Assert.Null(fixture.HistoryFilter);
        Assert.Equal("status", defaultRow.Kind);
    }

    [Fact]
    public async Task Create_priority_requires_its_own_grant_and_preserves_the_initial_version()
    {
        var fixture = new Fixture();
        var commands = new TicketCommands(null!, fixture, null!, null!, null!, TimeProvider.System);
        var input = new CreateTicketRequest(fixture.CustomerId, "Synthetic subject", "other", "Synthetic body", Priority: "Urgent");
        await Denied(() => commands.CreateAsync(fixture.Actor(TicketPermissions.Read, TicketPermissions.Create), Guid.NewGuid(), input, default), 403);
        var actor = fixture.Actor(TicketPermissions.Read, TicketPermissions.Create, TicketPermissions.Priority);
        await Denied(() => commands.CreateAsync(actor, Guid.NewGuid(), input with { Priority = "99" }, default), 400);

        var normal = fixture.Ticket();
        var urgent = Ticket.Create(fixture.CustomerId, new("other", "Other"), "Subject", "Body", fixture.ActorId,
            DateTimeOffset.UnixEpoch, priority: TicketPriority.Urgent);
        Assert.Equal(TicketPriority.Normal, normal.Priority);
        Assert.Equal(TicketPriority.Urgent, urgent.Priority);
        Assert.Equal(TicketStatus.New, urgent.Status);
        Assert.Equal(1, urgent.Version);
        Assert.Equal(TicketPriority.Urgent, Assert.Single(urgent.History).ToPriority);
    }

    private static async Task<TicketError> Denied(Func<Task> action, int status)
    {
        var result = await Assert.ThrowsAsync<TicketError>(action);
        Assert.Equal(status, result.Status);
        return result;
    }

    private sealed class StaffFixture(Guid allowed) : IStaffEligibility
    {
        public Guid[] Candidates { get; private set; } = [];
        public string? Permission { get; private set; }
        public Task<Guid[]> FilterByGrantAsync(Guid[] candidateIds, string permission, CancellationToken ct)
        {
            Candidates = candidateIds;
            Permission = permission;
            return Task.FromResult(candidateIds.Where(id => id == allowed).ToArray());
        }
        public Task<bool> HasGrantAsync(Guid staffId, string permission, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Fixture : ITicketStore, ICustomerAccessScope, ICustomerSupportLookup, IAuditWriter, IEligibleTicketOperator
    {
        public Guid ActorId { get; } = Guid.NewGuid();
        public Guid CustomerId { get; } = Guid.NewGuid();
        public TicketQueries Queries => new(this, this, this, this, this);
        public bool Scoped { get; set; } = true;
        public Ticket[] Rows { get; set; } = [];
        public TicketStatusCount[] Counts { get; set; } = [];
        public TicketVisibility? Visibility { get; set; }
        public int PageSize { get; private set; }
        public VerifiedCustomerSupportItem? Customer { get; set; }
        public int LookupCalls { get; private set; }
        public Guid[] Eligible { get; set; } = [];
        public Guid? OptionSubject { get; private set; }
        public TicketHistoryKind? HistoryFilter { get; private set; }
        public List<string> Audits { get; } = [];

        public TicketActor Actor(params string[] permissions) => new(ActorId, permissions.ToHashSet(StringComparer.Ordinal));
        public Ticket Ticket() => RY.Crm.Domain.Ticket.Create(CustomerId, new("other", "Other"), "Synthetic subject", "Synthetic body",
            ActorId, DateTimeOffset.UnixEpoch);
        public Guid[] ForOperator(Guid actorId) => Scoped && actorId == ActorId ? [CustomerId] : [];
        public Task<TicketStatusCount[]> StatusCountsAsync(TicketVisibility visibility, CancellationToken ct)
        {
            Visibility = visibility;
            return Task.FromResult(Counts);
        }
        public Task<Ticket[]> ListAsync(TicketVisibility visibility, TicketFilter filter, TicketPaging page, CancellationToken ct)
        {
            Assert.Equal(Visibility, visibility);
            PageSize = page.Size;
            return Task.FromResult(Rows);
        }
        public Task<VerifiedCustomerSupportItem?> FindVerifiedAsync(Guid id, CancellationToken ct)
        {
            Assert.Equal(CustomerId, id);
            LookupCalls++;
            return Task.FromResult(Customer);
        }
        public Task<Guid[]> OptionsAsync(Guid customerId, CancellationToken ct)
        {
            OptionSubject = customerId;
            return Task.FromResult(Eligible);
        }
        public Task<Ticket?> FindAsync(TicketVisibility visibility, Guid id, bool track, CancellationToken ct) =>
            Task.FromResult(Rows.SingleOrDefault(x => x.Id == id && visibility.Customers.Contains(x.CustomerId) &&
                (visibility.Supervised || x.AssigneeId == null || x.AssigneeId == visibility.Actor)));
        public Task<TicketHistory[]> HistoryAsync(TicketVisibility visibility, Guid id, TicketHistoryKind? kind, TicketPaging page, CancellationToken ct)
        {
            HistoryFilter = kind;
            return Task.FromResult(Rows.Single(row => row.Id == id).History.Where(row => kind.HasValue ? row.Kind == kind :
                row.Kind is TicketHistoryKind.Created or TicketHistoryKind.Status or TicketHistoryKind.Assignment).ToArray());
        }
        public Task WriteAsync(string module, string action, string targetType, Guid targetId, string outcome, string? reasonCode,
            Guid? actorId, CancellationToken ct)
        {
            Audits.Add(action);
            return Task.CompletedTask;
        }
        public Guid[] OperatorsForCustomer(Guid customerId, int limit) => throw new NotSupportedException();
        public Task<CustomerSupportProfile?> FindAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<CustomerSupportProfile?> FindByMobileAsync(string mobile, Guid[] ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> CanReceiveAsync(Guid actor, Guid customerId, CancellationToken ct) => throw new NotSupportedException();
        public Task LockWriteAsync(Guid actor, Guid key, CancellationToken ct) => throw new NotSupportedException();
        public Task LockTicketAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task LockCategoryAsync(string code, CancellationToken ct) => throw new NotSupportedException();
        public Task<TicketOperationReceipt?> ReceiptAsync(Guid actor, Guid key, CancellationToken ct) => throw new NotSupportedException();
        public Task<RecentTicket[]> RecentAsync(TicketVisibility visibility, Guid customerId, CancellationToken ct) => throw new NotSupportedException();
        public Task<TicketMessage[]> MessagesAsync(TicketVisibility visibility, Guid id, bool internalNote, TicketPaging page, CancellationToken ct) => throw new NotSupportedException();
        public Task<TicketCategory?> CategoryAsync(string code, bool track, CancellationToken ct) => throw new NotSupportedException();
        public Task<TicketCategory[]> CategoriesAsync(bool includeInactive, CancellationToken ct) => throw new NotSupportedException();
        public Task<Ticket?> FindOwnedAsync(Guid customerId, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<Ticket[]> ListOwnedAsync(Guid customerId, TicketPaging page, CancellationToken ct) => throw new NotSupportedException();
        public Task<TicketMessage[]> PublicMessagesOwnedAsync(Guid customerId, Guid id, TicketPaging page, CancellationToken ct) => throw new NotSupportedException();
        public void Add(Ticket ticket) => throw new NotSupportedException();
        public void Add(TicketCategory category) => throw new NotSupportedException();
        public void Add(TicketOperationReceipt receipt) => throw new NotSupportedException();
        public Task SaveAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
