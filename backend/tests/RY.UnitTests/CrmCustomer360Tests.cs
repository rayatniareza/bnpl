using Microsoft.Extensions.Configuration;
using RY.Audit.Contracts;
using RY.Crm.Application;
using RY.Crm.Domain;
using RY.Crm.Infrastructure;
using RY.Customers.Contracts;
using RY.Lending.Contracts;

namespace RY.UnitTests;

public class CrmCustomer360Tests
{
    [Theory]
    [InlineData("09120000001")]
    [InlineData("۰۰۹۸ ۹۱۲ ۰۰۰ ۰۰۰۱")]
    [InlineData("+٩٨-٩١٢-٠٠٠-٠٠٠١")]
    public void Normalizes_exact_mobile_and_numeric_uuid_characters(string term)
    {
        Assert.Equal("+989120000001", LookupIdentifier.Mobile(term));
        Assert.Equal(Guid.Parse("018f0a3b-09ca-4b67-8cb9-100000000001"),
            LookupIdentifier.CustomerId("۰۱۸f۰a۳b-٠٩ca-4b67-8cb9-100000000001"));
    }

    [Fact]
    public void Validation_denies_browse_bad_purpose_and_unbounded_pages()
    {
        var validator = new CustomerLookupValidator();
        Assert.False(validator.Validate(new CustomerLookupRequest("mobile", "0912", "customer_support", 1, 10)).IsValid);
        Assert.False(validator.Validate(new CustomerLookupRequest("name", "Customer", "customer_support", 1, 10)).IsValid);
        Assert.False(validator.Validate(new CustomerLookupRequest("mobile", "09120000001", "other", 1, 10)).IsValid);
        Assert.False(validator.Validate(new CustomerLookupRequest("mobile", "09120000001", "customer_support", 1001, 51)).IsValid);
    }

    [Fact]
    public void Configured_scope_does_not_inherit_grants_and_fails_closed_on_malformed_entry()
    {
        var actor = Guid.NewGuid();
        var id = Guid.NewGuid();
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var scope = new ConfiguredCustomerAccess(config);
        Assert.Empty(scope.ForOperator(actor));
        config[$"Crm:CustomerAccess:{actor:D}:0"] = id.ToString("D");
        Assert.Equal(id, Assert.Single(scope.ForOperator(actor)));
        Assert.Empty(scope.ForOperator(Guid.NewGuid()));
        config[$"Crm:CustomerAccess:{actor:D}"] = "invalid-override";
        Assert.Empty(scope.ForOperator(actor));
        config[$"Crm:CustomerAccess:{actor:D}"] = null;
        config[$"Crm:CustomerAccess:{actor:D}:unexpected"] = id.ToString("D");
        Assert.Empty(scope.ForOperator(actor));
        config[$"Crm:CustomerAccess:{actor:D}:1"] = "*";
        Assert.Empty(scope.ForOperator(actor));
    }

    [Fact]
    public async Task Out_of_scope_never_calls_owner_and_audit_has_no_attacker_supplied_identifier()
    {
        var fake = new Sources();
        var actor = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        var found = await fake.Queries.LookupAsync(actor, new("customerId", foreign.ToString("D"), "customer_support", 1, 20), default);
        Assert.Empty(found.Items);
        Assert.Equal(0, found.Total);
        Assert.Null(await fake.Queries.LendingAsync(actor, foreign, 1, default));
        Assert.Equal(0, fake.CustomerReads);
        Assert.Null(fake.LoanSubject);
        Assert.All(fake.Events, entry => Assert.Equal(Guid.Empty, entry.Target));
        Assert.Contains(("CustomerLookup", Guid.Empty, "Denied"), fake.Events);
        Assert.Contains(("CustomerLending", Guid.Empty, "Denied"), fake.Events);
    }

    [Fact]
    public async Task Lending_preserves_exact_owner_values_and_rejects_foreign_rows()
    {
        var fake = new Sources();
        var actor = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 29);
        fake.Rows = [new(Guid.NewGuid(), "RY-LN-1", Guid.NewGuid(), fake.Id, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "1", "0", "1", "9007199254740993", "0", "0", "Active", day,
            [new(Guid.NewGuid(), 1, day, "1", "0", "0", "1", false, 0, "Due")])];
        var response = await fake.Queries.LendingAsync(actor, fake.Id, 2, default);
        Assert.NotNull(response);
        Assert.Equal(fake.Id, fake.LoanSubject);
        Assert.Equal(2, response.Page);
        var loan = Assert.Single(response.Items);
        Assert.Equal(new("9007199254740993", "IRR"), loan.OutstandingPrincipal);
        Assert.Equal(new("1", "IRR"), Assert.Single(loan.Installments).RemainingPrincipal);
        Assert.Contains(("CustomerLending", fake.Id, "Succeeded"), fake.Events);
        fake.Rows[0] = fake.Rows[0] with { CustomerId = Guid.NewGuid() };
        await Assert.ThrowsAsync<InvalidOperationException>(() => fake.Queries.LendingAsync(actor, fake.Id, 2, default));
    }

    [Fact]
    public async Task Empty_missing_and_dependency_failure_are_not_interchangeable()
    {
        var fake = new Sources();
        var actor = Guid.NewGuid();
        var empty = await fake.Queries.LendingAsync(actor, fake.Id, 1, default);
        Assert.NotNull(empty);
        Assert.Empty(empty.Items);
        fake.Failure = new TimeoutException();
        await Assert.ThrowsAsync<TimeoutException>(() => fake.Queries.LendingAsync(actor, fake.Id, 1, default));
        fake.Failure = null;
        fake.Missing = true;
        Assert.Null(await fake.Queries.ProfileAsync(actor, fake.Id, default));
        Assert.Contains(("CustomerProfile", Guid.Empty, "NotFound"), fake.Events);
    }

    private sealed class Sources : ICustomerAccessScope, ICustomerSupportLookup, ILoanBook, IAuditWriter
    {
        public Guid Id { get; } = Guid.NewGuid();
        public int CustomerReads { get; private set; }
        public Guid? LoanSubject { get; private set; }
        public bool Missing { get; set; }
        public Exception? Failure { get; set; }
        public LoanSummary[] Rows { get; set; } = [];
        public List<(string Action, Guid Target, string Outcome)> Events { get; } = [];
        public Customer360Queries Queries => new(this, this, this, this, TimeProvider.System);
        public Guid[] ForOperator(Guid actorId) => [Id];
        public Guid[] OperatorsForCustomer(Guid customerId, int limit) => throw new NotSupportedException();
        public Task<VerifiedCustomerSupportItem?> FindVerifiedAsync(Guid authorizedCustomerId, CancellationToken ct) => throw new NotSupportedException();
        public Task<CustomerSupportProfile?> FindAsync(Guid authorizedCustomerId, CancellationToken ct)
        {
            CustomerReads++;
            return Task.FromResult<CustomerSupportProfile?>(Missing ? null : new(Id, "RY-C-1", null, null,
                "+9891*****001", "Active", "NotStarted", DateTimeOffset.UnixEpoch));
        }
        public Task<CustomerSupportProfile?> FindByMobileAsync(string canonicalMobile, Guid[] authorizedCustomerIds, CancellationToken ct) =>
            FindAsync(Id, ct);
        public Task<LoanSummary[]> ListAsync(Guid? customerId, Guid? id, int page, CancellationToken ct)
        {
            LoanSubject = customerId;
            return Failure is null ? Task.FromResult(Rows) : Task.FromException<LoanSummary[]>(Failure);
        }
        public Task WriteAsync(string module, string action, string targetType, Guid targetId, string outcome, string? reasonCode,
            Guid? actorId, CancellationToken ct)
        {
            Assert.True(ct.CanBeCanceled);
            Events.Add((action, targetId, outcome));
            return Task.CompletedTask;
        }
        public Task<decimal> OutstandingTotalAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<Guid> OpenAsync(LoanOpening opening, CancellationToken ct) => throw new NotSupportedException();
        public Task<long> ReduceForRefundAsync(Guid loanId, Guid refundId, long grossRefund, CancellationToken ct) => throw new NotSupportedException();
    }
}
